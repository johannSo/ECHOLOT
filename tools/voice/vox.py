"""Memory-light, batched CPU inference for VoxCPM2 (Apache-2.0).
- weights are memory-mapped (file-backed, no copy), bf16 -> uses AMX where available
- one text is synthesised as a batch of N takes at once (same prefix, different noise), ~N x cheaper per take"""
import os, sys, glob, json, time
os.environ.setdefault('OMP_WAIT_POLICY', 'passive'); os.environ.setdefault('GOMP_SPINCOUNT', '0')
os.environ.setdefault('KMP_BLOCKTIME', '0')
import torch, numpy as np
torch.set_num_threads(int(os.environ.get('T', '2')))
import torch.nn.init as I
for f in ('kaiming_uniform_', 'uniform_', 'normal_', 'xavier_uniform_', 'trunc_normal_', 'kaiming_normal_'):
    setattr(I, f, lambda t, *a, **k: t)
from safetensors.torch import load_file
from transformers import LlamaTokenizerFast
from voxcpm.model import voxcpm2 as V
from voxcpm.model.utils import get_dtype
from voxcpm.modules.minicpm4.model import apply_rotary_pos_emb
P = glob.glob('/opt/voice/hf/hub/models--openbmb--VoxCPM2/snapshots/*/')[0]

class Vox:
    def __init__(self, maxlen=800):
        cfg = V.VoxCPMConfig.model_validate_json(open(P + 'config.json').read()); cfg.max_length = maxlen; self.maxlen = maxlen
        tok = LlamaTokenizerFast.from_pretrained(P)
        vae = V.AudioVAEV2(config=cfg.audio_vae_config)
        ck = torch.load(P + 'audiovae.pth', map_location='cpu', weights_only=True, mmap=True); ck = ck.get('state_dict', ck)
        vae.load_state_dict(ck, assign=True)
        m = V.VoxCPM2Model(cfg, tok, vae, None, device='cpu')
        sd = load_file(P + 'model.safetensors')
        miss, unexp = m.load_state_dict(sd, strict=False, assign=True)
        bad = [k for k in miss if not k.startswith('audio_vae')]
        assert not bad and not unexp, (bad[:5], unexp[:5])
        dt = get_dtype(m.config.dtype)
        for n, c in m.named_children():
            if n != 'audio_vae': c.to(dt)
        m.audio_vae.to(torch.float32); self.m = m.eval(); self.dt = dt; self.sr = m.sample_rate; self.B = 1; self.cache = {}

    def prompt(self, ref=None, prompt_wav=None, prompt_text=None):
        k = (ref, prompt_wav, prompt_text)
        if k not in self.cache: self.cache[k] = self.m.build_prompt_cache(prompt_text=prompt_text, prompt_wav_path=prompt_wav, reference_wav_path=ref)
        return self.cache[k]

    @torch.inference_mode()
    def gen(self, text, n=4, seed=0, ref=None, prompt_wav=None, prompt_text=None, cfg=2.0, steps=10, ratio=6.0, temperature=1.0, verbose=False):
        m = self.m; ps, ld = m.patch_size, m.audio_vae.latent_dim
        pc = self.prompt(ref, prompt_wav, prompt_text) if (ref or prompt_wav) else {}
        toks = list(m.text_tokenizer((pc.get('prompt_text', '') or '') + text)) + [m.audio_start_token]
        ntext = len(m.text_tokenizer(text)); L = len(toks)
        T, F_, TM, AM = [], [], [], []
        if 'ref_audio_feat' in pc:
            a, b, c, d = m._make_ref_prefix(pc['ref_audio_feat'], 'cpu'); T.append(a); F_.append(b); TM.append(c); AM.append(d)
        T.append(torch.tensor(toks, dtype=torch.int32)); F_.append(torch.zeros(L, ps, ld)); TM.append(torch.ones(L, dtype=torch.int32)); AM.append(torch.zeros(L, dtype=torch.int32))
        if 'audio_feat' in pc:
            pf = pc['audio_feat']; T.append(torch.zeros(len(pf), dtype=torch.int32)); F_.append(pf); TM.append(torch.zeros(len(pf), dtype=torch.int32)); AM.append(torch.ones(len(pf), dtype=torch.int32))
        t = torch.cat(T)[None].long(); f = torch.cat(F_)[None].to(self.dt); tm = torch.cat(TM)[None, :, None]; am = torch.cat(AM)[None, :, None]
        maxf = min(int(ntext * ratio + 10), self.maxlen - t.shape[1] - 1)
        if self.B != n:
            for lm in (m.base_lm, m.residual_lm): lm.setup_cache(n, self.maxlen, 'cpu', self.dt)
            self.B = n
        fe = m.enc_to_lm_proj(m.feat_encoder(f))
        emb = tm * m.base_lm.embed_tokens(t) + am * fe
        h, kv = m.base_lm(inputs_embeds=emb, is_causal=True); m.base_lm.kv_cache.fill_caches(kv)
        h = m.fsq_layer(h) * am + h * tm; lm_h = h[:, -1].expand(n, -1)
        r, kv = m.residual_lm(inputs_embeds=m.fusion_concat_proj(torch.cat((h, am * fe), -1)), is_causal=True); m.residual_lm.kv_cache.fill_caches(kv)
        res_h = r[:, -1].expand(n, -1); cond = f[:, -1].expand(n, -1, -1)
        torch.manual_seed(seed); seq = []; end = [None] * n
        ctx = min(3, len(pc['audio_feat'])) if 'audio_feat' in pc else 0
        for i in range(maxf):
            mu = torch.cat((m.lm_to_dit_proj(lm_h), m.res_to_dit_proj(res_h)), -1)
            p = m.feat_decoder(mu=mu, patch_size=ps, cond=cond.transpose(1, 2).contiguous(), n_timesteps=steps, cfg_value=cfg, temperature=temperature).transpose(1, 2)
            seq.append(p); cond = p
            stop = m.stop_head(m.stop_actn(m.stop_proj(lm_h))).argmax(-1).tolist()
            for j in range(n):
                if end[j] is None and i > 2 and stop[j]: end[j] = i + 1
            done = sorted(e for e in end if e is not None)
            if len(done) == n or (len(done) >= (n + 1) // 2 and i > 1.35 * done[len(done) // 2] + 6): break  # drop runaways
            if verbose and i % 20 == 0: print(i, end, flush=True)
            e = m.enc_to_lm_proj(m.feat_encoder(p.unsqueeze(1)))[:, 0]
            lm_h = m.fsq_layer(m.base_lm.forward_step(e, torch.tensor([m.base_lm.kv_cache.step()])).clone())
            res_h = m.residual_lm.forward_step(m.fusion_concat_proj(torch.cat((lm_h, e), -1)), torch.tensor([m.residual_lm.kv_cache.step()])).clone()
        X = torch.stack(seq, 1).float()  # n, t, ps, ld
        if ctx: X = torch.cat([pc['audio_feat'][-ctx:].float()[None].expand(n, -1, -1, -1), X], 1)
        out = []
        for j in range(n):
            e = end[j]
            z = X[j, :ctx + (e or len(seq))].reshape(1, -1, ld).transpose(1, 2)
            with m.audio_vae.streaming_decode() as sd:  # chunked: keeps the memory peak small
                w = torch.cat([sd.decode_chunk(z[:, :, a:a + 16].contiguous()).squeeze() for a in range(0, z.shape[2], 16)])[ctx * ps * m._decode_chunk_size:]
            out.append((w.numpy().copy(), e is not None))
        return out

def _attn_step(at, h, cos, sin, pos, rows, kv, K):
    B = h.shape[0]; H, D, G = at.num_heads, at.head_dim, at.num_key_value_heads
    q = at.q_proj(h).view(B, H, 1, D); k = at.k_proj(h).view(B, G, 1, D); v = at.v_proj(h).view(B, G, 1, D)
    if cos is not None:
        q, k = apply_rotary_pos_emb(q, k, cos, sin)
    kc, vc = kv; kc[rows, :, pos] = k[:, :, 0]; vc[rows, :, pos] = v[:, :, 0]
    m = (torch.arange(K)[None] <= pos[:, None])[:, None, None, :]
    o = torch.nn.functional.scaled_dot_product_attention(q.contiguous(), kc[:, :, :K].contiguous(), vc[:, :, :K].contiguous(), attn_mask=m, enable_gqa=True)
    return at.o_proj(o.reshape(B, H * D))

def lm_step(lm, h, pos, cache):
    """MiniCPMModel.forward_step with an individual position per batch row (lets lines with different prefix lengths share a batch)"""
    rows = torch.arange(h.shape[0]); K = int(pos.max()) + 1; cos = sin = None
    if lm.rope_emb is not None:
        c, s_ = lm.rope_emb(pos); cos, sin = c[:, None, None, :], s_[:, None, None, :]
    for i, l in enumerate(lm.layers):
        h = h + _attn_step(l.self_attn, l.input_layernorm(h), cos, sin, pos, rows, (cache[0][i], cache[1][i]), K)
        h = h + l.mlp(l.post_attention_layernorm(h))
    return lm.norm(h)

class VoxMulti(Vox):
    """Continuous batch over several lines x several takes; finished rows are dropped from the batch."""
    @torch.inference_mode()
    def gen_many(self, jobs, n=3, seed=0, cfg=2.0, steps=10, ratio=6.0):
        """jobs: [(text, ref_wav)] -> [[(wav, ok) x n] ...]"""
        m = self.m; ps, ld = m.patch_size, m.audio_vae.latent_dim; J = []
        for text, ref in jobs:
            pc = self.prompt(ref); toks = list(m.text_tokenizer(text)) + [m.audio_start_token]; L = len(toks)
            a, b, c, d = m._make_ref_prefix(pc['ref_audio_feat'], 'cpu')
            t = torch.cat([a, torch.tensor(toks, dtype=torch.int32)])[None].long(); f = torch.cat([b, torch.zeros(L, ps, ld)])[None].to(self.dt)
            tm = torch.cat([c, torch.ones(L, dtype=torch.int32)])[None, :, None]; am = torch.cat([d, torch.zeros(L, dtype=torch.int32)])[None, :, None]
            fe = m.enc_to_lm_proj(m.feat_encoder(f)); h, k1 = m.base_lm(inputs_embeds=tm * m.base_lm.embed_tokens(t) + am * fe, is_causal=True)
            h = m.fsq_layer(h) * am + h * tm; r, k2 = m.residual_lm(inputs_embeds=m.fusion_concat_proj(torch.cat((h, am * fe), -1)), is_causal=True)
            J.append((t.shape[1], int((L - 1) * ratio + 10), h[:, -1], r[:, -1], k1, k2))
        R = [(j, k) for j in range(len(jobs)) for k in range(n)]; B = len(R); mp = max(x[0] for x in J); cap = min(self.maxlen, mp + max(x[1] for x in J) + 2)
        def mk(lm, w):
            c = lm.config; z = torch.zeros(2, c.num_hidden_layers, B, c.num_key_value_heads, cap, J[0][w][0][0].shape[-1], dtype=self.dt)
            for i, (j, _) in enumerate(R):
                for q, (k_, v_) in enumerate(J[j][w]): z[0, q, i, :, :J[j][0]] = k_[0]; z[1, q, i, :, :J[j][0]] = v_[0]
            return z
        C1, C2 = mk(m.base_lm, 4), mk(m.residual_lm, 5); pos = torch.tensor([J[j][0] for j, _ in R]); lm_h = torch.cat([J[j][2] for j, _ in R]); res_h = torch.cat([J[j][3] for j, _ in R]); lim = [J[j][1] for j, _ in R]; J = None
        cond = torch.zeros(B, ps, ld, dtype=self.dt); torch.manual_seed(seed); act = list(range(B)); seq = [[] for _ in R]; ok = [False] * B; ln = [0] * B; i = 0
        while act:
            p = m.feat_decoder(mu=torch.cat((m.lm_to_dit_proj(lm_h), m.res_to_dit_proj(res_h)), -1), patch_size=ps, cond=cond.transpose(1, 2).contiguous(), n_timesteps=steps, cfg_value=cfg).transpose(1, 2); cond = p
            stop = m.stop_head(m.stop_actn(m.stop_proj(lm_h))).argmax(-1).tolist(); keep = []
            for x, r in enumerate(act):
                seq[r].append(p[x].float()); done = sorted(len(seq[q]) for q in range(B) if ok[q] and R[q][0] == R[r][0])
                if i > 2 and stop[x]: ok[r] = True
                elif len(seq[r]) >= lim[r] or int(pos[x]) + 1 >= cap or (len(done) >= (n + 1) // 2 and i > 1.4 * done[-1] + 6): pass
                else: keep.append(x)
            i += 1
            if len(keep) < len(act):
                act = [act[x] for x in keep]
                if not act: break
                kx = torch.tensor(keep); C1 = C1[:, :, kx]; C2 = C2[:, :, kx]; pos = pos[kx]; p = p[kx]; cond = p
            e = m.enc_to_lm_proj(m.feat_encoder(p.unsqueeze(1)))[:, 0]
            lm_h = m.fsq_layer(lm_step(m.base_lm, e, pos, C1)); res_h = lm_step(m.residual_lm, m.fusion_concat_proj(torch.cat((lm_h, e), -1)), pos, C2); pos = pos + 1
        C1 = C2 = None; out = [[] for _ in jobs]
        for r, (j, _) in enumerate(R):
            z = torch.stack(seq[r]).reshape(1, -1, ld).transpose(1, 2)
            with m.audio_vae.streaming_decode() as sd: w = torch.cat([sd.decode_chunk(z[:, :, a:a + 16].contiguous()).squeeze() for a in range(0, z.shape[2], 16)])
            out[j].append((w.numpy().copy(), ok[r]))
        return out

if __name__ == '__main__':
    import soundfile as sf
    t0 = time.time(); v = Vox(); print('load', time.time() - t0, open('/proc/self/status').read().split('RssAnon:')[1].split('\n')[0], flush=True)
    for n in map(int, sys.argv[2:]):
        c = time.process_time(); a = time.time()
        o = v.gen('(A calm German man)Sauber. Jetzt Schub. Ein wenig genügt.', n=n, seed=1)
        d = sum(len(w) for w, _ in o) / v.sr; cpu = time.process_time() - c
        print(n, 'audio', round(d, 2), 'cpu', round(cpu, 1), 'cpu/s', round(cpu / d, 1), 'wall', round(time.time() - a), [k for _, k in o], flush=True)
        for j, (w, _) in enumerate(o): sf.write(f'{sys.argv[1]}/bt_{n}_{j}.wav', w, v.sr)
    print(open('/proc/self/status').read().split('RssAnon:')[1].split('\n')[0])

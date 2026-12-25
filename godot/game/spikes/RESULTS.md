# A4: six risks, results

Measured on "pc": GTX 1080 (driver 580, steady 2025 MHz), Godot 4.8-stable .NET, Forward+, 1280×720 for timings (1280×683 for most checks).
"Source" means read in the engine source at tag 4.8-stable, not measured. "Estimate" is marked as such.

| # | Verdict | In one line |
|---|---|---|
| S1 | **works with a workaround** | `Camera3D.Far = 1e13` culls everything. A custom projection without far plane works, but Godot's `SpotLight3D` does not light with it: compute the two lamps in our shaders |
| S2 | **works** | White reads 3.1816 (wanted 3.1831 ± 1 %), shadow reads 0, also for standard materials, in all four splits, with and without MSAA |
| S3 | **works** | Atmosphere and COMPOSE run as compute stages, coverage arrives in alpha, no dark seams at MSAA off, 2×, 4× |
| S4 | **works** | Atmosphere and clouds before Godot's transparent pass, the rest of the chain after it |
| S5 | **works** | Geometry, skins, morphs and `CUSTOM0` match the source. Pictures need another import setting (below) |
| S6 | **open until the laptop is measured** | GTX 1080: empty frame 0.14 ms, with our post chain 1.66 ms, of which the exposure meter alone is 1.03 ms |

## Plan changes needed
1. **Rule 6:** no `SpotLight3D`. Lamps are uniforms (`uLampPos0` …) in *every* lit shader. Godot's `StandardMaterial3D` cannot do that, so models that a lamp can light need our own standard shader (S1).
2. **Rule 7:** two effects instead of one: atmosphere … clouds at `PreTransparent`, bloom … FXAA at `PostTransparent` (S4).
3. **Mobile renderer is no fallback:** its depth buffer has 24 bits, and near/z is 0 at 1e9 m (S6).
4. **Meter stage:** do not port it as one fragment (S6).

## Traps, most expensive first
- **C#: always write `GetColorTexture(false)` and `GetDepthTexture(false)`.** Without the argument C# picks a deprecated overload that returns the *multisampled* texture as soon as MSAA is on. No error, only torn pictures.
- Apply the projection again after every change of window size or field of view. The window gets its final size after `_Ready`.
- Godot's resolved depth is the **average** of the samples: wrong at every outline for near/z. Resolve depth ourselves (S3).
- The scene colour has no copy-from bit: `TextureGetData` fails on it, read it through a compute pass (`Gpu.ReadFrame`).
- Pass cached `StringName`s to `GlobalShaderParameterSet`: 40 calls cost 33–44 µs per frame, with plain strings 255–346 µs.
- `StandardMaterial3D` uses Burley and specular 0.5 by default (3.2188 instead of 3.1831). Set `DiffuseMode = Lambert`.

---

## S1 Near 0.05, far 1e13
**What breaks.** From far/near ≈ 2^24 on (far > 840 km) the far plane rounds to zero in single precision. The culling then drops every object (measured: 0 visible) and logs an error per frame. `FarCamera.cs` hands over a matrix whose far plane is a side plane 1e17 m away:

```csharp
var p = new Projection(
    new Vector4(f * h / w, 0, 1e-18f, 0),   // 1e-18 only keeps the far plane's normal from being zero
    new Vector4(0, f, 0, 0),
    new Vector4(0, 0, -1, -1),
    new Vector4(0, 0, -2 * near, 0));       // f = 1 / tan(fov / 2)
RenderingServer.CameraSetXRProjections(cam.GetCameraRid(), [p], []);
```
Setting `Fov`, `Near` or `Far` on the node switches back to Godot's matrix, so leave them alone or apply again afterwards. The call is marked experimental. It works without XR.

**Measured with it** (30 frames, camera turning):
- Depth is exactly near/z, 0 = infinity: 0.86406 m, 9580.6 m and 8.3332e8 m read back within 1e-4.
- Two surfaces 1e-5 of their distance apart (0.01 mm at 1 m, 10 km at 1e9 m): no wrong pixel. At 1e-6 there are wrong pixels at all three distances.
- Objects behind and beside the camera are culled (9 of 49 visible). Sun shadows with their own distance of 1400 m are intact.
- **Both `SpotLight3D` vanish**: the light cluster computes ∞/∞ (source: `adjust_perspective_znear`). Lamps from uniforms with the formula of `LAMP_GLSL` work. Side effect: no cluster has to be built.

Picture `pictures/s1_far_plane.webp`: Godot's spotlights gone, own lamps, alternative.

**Alternative, tested, not recommended:** `Far = 800000` and in every shader `if (!IN_SHADOW_PASS) POSITION.z = near;`, plus `InstanceSetIgnoreCulling` for far bodies. Spotlights work, but every material without that line is off in depth by z²/far (1.2 m at 1 km, 31 m at 5 km, calculated).

## S2 Own sunlight in `light()`
```glsl
render_mode ambient_light_disabled, fog_disabled, specular_disabled;
global uniform vec3 uSunColor;
void fragment() { ALBEDO = vec3(0.); SPECULAR = 0.; ROUGHNESS = 1.; EMISSION = /* everything but the sun */; }
void light() { if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += uSunColor * alb / PI * max(dot(NORMAL, LIGHT), 0.) * ATTENUATION; }
```
| HDR buffer, sun (10, 9.85, 9.55) | read | wanted |
|---|---|---|
| lit, at 4 / 30 / 200 / 900 m (one per split), own and standard | 3.1816 3.1348 3.0391 | 3.1831 3.1354 3.0399 |
| 60° to the sun | 1.5908 | 1.5915 |
| shadow, all of the above | 0.0000 | 0 |

The same at MSAA 4× and with blended splits. **Standard materials:** `LightColor = (E / max(E)).LinearToSrgb()`, `LightEnergy = max(E) / π`, Lambert, `LightAngularDistance = 0`.

**Splits.** Half extent of each split (calculated from the source: ball around the view slice), 4096 atlas = 2048 per split:

| Split | 1 | 2 | 3 | 4 |
|---|---|---|---|---|
| up to | 7 m | 53 m | 400 m | 1400 m |
| half extent (browser: 9 / 70 / 900) | 9.6 m | 71 m | 539 m | 1856 m |
| texel | 0.9 cm | 7 cm | 53 cm | 181 cm |

So the sizes can be matched. What cannot be matched: Godot redraws all splits every frame (the browser version redraws the far one every 16–60 frames), and the ball ends at the split distance, so fine shadows reach about half as far ahead. The shadow factor has 8 bits.

**Cost** (234 k triangles visible, 877 k casters): total GPU 0.29 ms without shadows, 0.75 with one split, 0.73 with two, 0.96 with four. With four splits: shadow drawing 0.50, set-up 0.12, reading 0.04. All casters are drawn four times (3.5 M triangles) because one MultiMesh has one bounding box. Recommended, not measured: one caster MultiMesh per distance ring with a tight box, so that Godot can cull it per split.

**Global uniforms:** vec3, vec4 and mat4 arrive in the frame in which they are set.

## S3 Post effect with depth, MSAA and coverage
- Order: own resolve → sky (half resolution, 16 steps, two images) → COMPOSE. `post/sky.glsl` and `post/compose.glslinc` are ports of `SKY_FRAG` (without flattening and the Titan cases) and `COMPOSE` (body unchanged).
- **Coverage works by itself:** Godot clears alpha to 0, opaque surfaces write 1, the resolve averages. Seen: 2/4 at 2×; 1/4, 2/4, 3/4 at 4×.
- **Resolve once ourselves** (`post/resolve_ms.glsl`): average colour, take sample 0 of depth. Its colour equals Godot's in every pixel. Godot's depth was off by more than 2 % in every partly covered pixel (4221 of 4221). Leave `AccessResolvedColor/Depth` off.
- **Seams:** 0 of 1272 outline pixels darker than both sides *and* darker than the full-resolution reference, at MSAA off, 2×, 4×, on the ground and from orbit. Against scattering at full resolution, COMPOSE is off by 4 % on average at outlines with thin masts, plain interpolation by 29 %.
- **Y axis:** put the flip into the matrix on the C# side (`-f` in the second column of the projection that gets inverted). No shader needs to know about it.
- Render targets: `buffers.CreateTexture("name", …)`. Godot frees them when size or MSAA change.
- Shaders as imported `.glsl` with `#include` work, also in the exported build.

```csharp
effect.EffectCallbackType = EffectCallbackTypeEnum.PreTransparent;
var b = (RenderSceneBuffersRD)data.GetRenderSceneBuffers();
Rid ms = b.GetColorTexture(true), one = b.GetColorTexture(false);   // never without the argument
```
Picture `pictures/s3_atmosphere.webp`: MSAA off, 4×, from orbit at 4×.

## S4 Transparent things after the clouds
**Recommended:** atmosphere and clouds at `PreTransparent`, write the result back, Godot draws its transparent objects on top with the normal depth test, everything else at `PostTransparent`.

- Write back with a full-screen triangle into `GetColorTexture(msaa)`: with MSAA it must be the **multisampled** texture, since Godot resolves again after the transparent pass (`AtmoFx.WriteBack`).
- Measured with MSAA off, 2× and 4×: creature inside, before and behind the cloud visible, correctly hidden behind a nearer pillar.
- **Things beyond the haze** (rings, sun, aurora) are now drawn after it. They stay right if their shader applies the haze of the last stage itself: `c = c * texture(uAtmoT, SCREEN_UV).rgb + texture(uAtmoL, SCREEN_UV).rgb`, normal alpha blending. Same picture as drawn before the haze (2.541 1.487 0.859 both ways). The textures go to the material as `Texture2Drd`; set the RID again after a resize. Tested for the atmosphere; clouds need their own L and T in the same way.

| Other option | Result |
|---|---|
| Effect after the transparent pass | wrong: clouds paint over the creatures |
| Drawing inside the effect with RenderingDevice | works, also with MSAA, but needs own vertex data, skinning and pipelines |
| Second viewport | +0.13 ms and +63 MB even when empty, and only last frame's depth. Cost measured, not built |

Picture `pictures/s4_after_clouds.webp`: recommended, and the wrong order.

---

## a) 1500 tiles, one draw call per mesh step
Works (`TileField.cs`): one `MultiMesh` per step, instance transforms stay identity, the vertex shader reads its row with `texelFetch(uData, ivec2(k, uBase + INSTANCE_ID), 0)`. `VisibleInstanceCount` changes every frame, one `TextureUpdate` carries all rows. Seen: 3 draws for 3 steps in the picture, the same shader in the depth and shadow passes.
- `CustomAabb` must be set, otherwise the tiles are culled at the origin.
- Tiles outside the view: a second MultiMesh with `CastShadow = ShadowsOnly`.
- The test scene has holes at the lower edge: its simple tile selection is narrower than the picture corners. The method is not the reason.

## b) 1536 layers
Works: `Texture2DArrayRD` over `TextureCreate`, 2048 layers are allowed on the GTX 1080. The UHD 620 still has to be checked (`Rd.LimitGet(MaxTextureArrayLayers)`).
`Rd.TextureUpdate(texture, layer, bytes)` replaces one layer: 16 tiles per frame (834 KB, two arrays) take 0.23 ms on the CPU (longest 0.62 ms), the median frame goes from 0.64 to 0.91 ms, no extra long frames. Read back: the layer is right, others are untouched.

## c) Exposure without waiting
`Rd.TextureGetDataAsync` or `BufferGetDataAsync`, the next request only after the last answer: 1604 values, none wrong, about one drawn frame old. Asking takes under 0.01 ms, waiting (`BufferGetData`) 0.57 ms even in a nearly empty frame.

## d) Inverse sRGB in the last stage
Right: largest difference 1/255 over 9216 values (1100 of them differ by 1). `toLinear` in `post/fxaa.glsl`.

## e) MSAA at run time
`GetViewport().Msaa3D = …` works in both directions. The slowest of the next four frames took 17–34 ms on a 60 Hz display, so at most one picture is lost. Tested with a tiny scene: the first switch with all real materials may compile pipelines.

---

## S5 Models and pictures
**Geometry.** Ship, cockpit, astronaut, lunar rocks, `enc_fan` and `eur_grazer_hi`, imported and through `GltfDocument`: triangles, surfaces, morphs (6), joints (33, 55) and position ranges equal the GLB, `CUSTOM0` carries `TEXCOORD_2/3` with exactly the source's ranges. Vertex counts are equal or up to 6 % higher, because Godot splits vertices when it adds tangents (cockpit 188,529 instead of 178,074).

**Two faults in the current import** (`embedded_image_handling = 3`):
- Pictures arrive **without mip levels**: distant surfaces will shimmer.
- They stay uncompressed. All 29 models hold 356 Mpx, that is about 1.9 GB of video memory with mips; ship, cockpit and astronaut alone 0.83 GB. The UHD 620 takes this from main memory.

**Recommended: keep the import and add `bc_import.gd` as import script.** It packs normal maps as BC5, the rest as BC1 (BC3 with alpha), with mips, inside the `.scn`, which Godot compresses with zstd.

| All 29 models | now | with `bc_import.gd` |
|---|---|---|
| `.godot/imported` | 552 MB | **242 MB** |
| video memory for pictures | ~1.9 GB (with mips, calculated) | **345 MB** |
| export (A2 measured 789 MB) | 789 MB | about 480 MB (calculated) |
| import time | – | 27 s |

In `godot/tools/assets.mjs`, `SCENE_PARAMS`: `'import_script/path': '"res://…/bc_import.gd"'`. Move the script out of `spikes/` first, since that folder goes after Gate 1.

**The ways compared**, six models, i7 X 980, one thread, single runs:

| Way | Size | Load, editor build with GPU | Release build | Pictures become |
|---|---|---|---|---|
| lossless in the scene (now) | 219 MB | 2.8 s | 4.8 s | RGBA8, no mips |
| **block-compressed in the scene** | **97 MB** | **0.75 s** | **1.9 s** | BC1/BC3/BC5 + mips |
| (1) embedded as Basis Universal | 235 MB | 10.3 s | not exported | BC7/BC5 + mips |
| pictures extracted, lossless | 153 MB | 5.7 s | not exported | RGBA8 + mips |
| (2) raw GLB, `GltfDocument` on a worker | 36 MB | 4.8 s | 3.6 s | RGBA8, no mips |

- (2) is available in export templates, works on a `Thread`, creates missing tangents (flag 8), skins, morphs and `CUSTOM0`. But templates contain no texture encoder, so pictures stay uncompressed in video memory.
- (3) pictures as raw WebP: smallest download (47 MB for all), but the same decoding and the same 1.9 GB as (2). Not built, since (2) already measures it.

**Quality**, 2048² crops, one thread:

| | file | video memory | load | colour (hull) | normals: mean angle error (hull / rock / suit) |
|---|---|---|---|---|---|
| BC1 / BC5 | 2.8 / 5.6 MB, zstd → 53–88 % | 2.8 / 5.6 MB | 1–2 ms | 37.8 dB | 0.67° / 1.27° / 1.02° |
| BC7 | 5.6 MB, zstd → 43–85 % | 5.6 MB | 2 ms | 49.1 dB | 0.63° / 1.23° / 0.87° |
| Basis (UASTC) | 1.8–3.9 MB | 5.6 MB | 110–280 ms | 49.3 dB | 0.94° / 1.78° / 1.34° |
| lossy WebP 0.9 | 0.4–2.1 MB | 17–22 MB | 70–160 ms | 45.2 dB | 0.67° / 1.12° / 1.35° |

The hull looks the same from close by with BC1 (compared by eye). If small print in the cockpit suffers, use `COMPRESS_BPTC` for that one picture.

**KTX2 maps:** all load, in the release build too, but **Godot unpacks every map marked sRGB to RGBA8 and converts it to linear in 8 bits** (source: "TODO srgb native support"). That concerns 27 of 28 maps: the Moon takes 178 MB instead of 44 MB, dark tones get coarse steps, and `source_color` in the shader would convert twice.
Fix for the converter: set the transfer byte (offset `dfdByteOffset + 14`) from 2 to 1 and use `source_color` in the shader. Tested with Moon and Ariel: BC7, 44 instead of 178 MB, same picture (50 dB). Loading takes 0.7 s for 8192×4096 either way, so do it on a thread.

## S6 Cost
**Verdict open:** the limit of 6 ms applies to the UHD 620, which only the laptop can show.
**Estimate**, from raw computing power only (GTX 1080 about 20 times the UHD 620): empty frame plus "low" post chain without the meter 0.55 ms → about 11 ms. That would miss the limit; dynamic resolution and fewer stages would be needed. Treat it as a warning, not a result.

### Measuring on the laptop
```bash
godot/game/spikes/laptop.sh <folder>    # builds a stand-alone program, 159 MB
<folder>/measure.sh                     # on the laptop: charger in, browser closed, about 3 minutes
```
It opens a 1280×720 window and writes `report-*.md` with all set-ups below. Tried here with the release build: it ran through and wrote its report.

### Where the time goes
Stages on the GTX 1080 in ms (median of 150 frames). The terrain table is under S2.

| Stage | post, MSAA off | post, MSAA 2× | low (8 steps, third) |
|---|---|---|---|
| depth prepass + opaque (empty) | 0.05 | 0.09 | 0.05 |
| resolves (Godot + ours) | – | 0.21 | – |
| sky | 0.11 | 0.11 | 0.04 |
| compose | 0.12 | 0.12 | 0.11 |
| bloom | 0.10 | 0.10 | 0.10 |
| **meter** | **1.03** | **1.03** | **1.03** |
| final + FXAA | 0.14 | 0.14 | 0.14 |
| Godot's copy to the screen | 0.05 | 0.05 | 0.05 |
| **total** | **1.66** | **1.90** | **1.57** |

The meter reads some 2,600 texels in *one* fragment, so one shader core does it alone. A compute histogram should make it negligible (not measured).

### What an empty scene costs, and what settings change
Empty Forward+ frame 0.135 ms: prepass 0.02, opaque 0.03, copy to the screen 0.04, the rest is set-up. MSAA 2× 0.27, 4× 0.40. Unused features (SDFGI, volumetric fog, decals, probes) do not appear in the GPU time marks at all when nothing uses them. 213 MB video memory, 82 MB of it our tile arrays.

| Setting | empty | land, 4 splits | land + post, 2× | memory |
|---|---|---|---|---|
| default | 0.135 | 0.963 | 2.817 | 213 MB empty |
| `cluster_builder/max_clustered_elements = 32` | 0.136 | 0.992 | 2.839 | −10 MB |
| `positional_shadow/atlas_size = 0` | 0.135 | 0.958 | 2.806 | same |
| `depth_prepass/enable = false` | 0.133 | 0.939 | 2.773 | same |
| `soft_shadow_filter_quality = 0` | 0.136 | 1.045 | 2.785 | same |
| directional atlas 2048 | – | 0.840 | – | −25 MB |
| **Mobile renderer** (needs `hdr_2d`) | 0.121 | 0.849 | 2.653 | −13 MB |

Differences below about 0.05 ms are noise. Worth setting: cluster elements 32, atlas size by quality level. The depth prepass must be judged on the laptop with real materials.
- **Sky light:** not updated 0.136 ms, so free. A `Realtime` sky costs 0.42 ms per frame and always has size 256. Use `Quality` with size 64 and change it rarely; the cost of a single update was not measured.
- **Mobile:** 6–12 % cheaper here, but near/z fails in its 24-bit depth (0 at 1e9 m, 0.5 % off at 10 km).

## Loose ends
- **Rare hang while quitting**, after all results: twice in the full benchmark, four times in early runs of `s1`–`s3` (up to three at once). The last run of every spike, about 25 others and the release build ended normally. Cause unknown, no stack trace caught. Watch for it in the real game.
- "uniform set cache instance(s) still in use" at exit is harmless: `UniformSetCacheRD` entries live until the end.
- Not tested: terrain plus real materials under MSAA, `light()` with metal and gloss, the UHD 620, Windows.

## Running the spikes
```bash
R=godot/tools; $R/gpu-lock.sh $R/offscreen.sh godot --display-driver wayland --path godot/game res://spikes/s2.tscn -- --msaa 4 --out /tmp/s2.png
```
`s1` … `s5`, `extras` (b, c, d), `msaa` (e), `bench` (S6, a). Exit code 0 means all checks passed. `s5` needs `s5_prepare.sh` first.

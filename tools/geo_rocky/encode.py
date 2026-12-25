"""Encode queued mip chains to KTX2/ETC1S (slow; run per id). usage: encode.py moon mars ..."""
from common import *
import shutil
env = dict(os.environ, LD_LIBRARY_PATH=KTX + '/lib')
for b in sys.argv[1:]:
    j = json.load(open(os.path.join(WORK, b + '.enc.json'))); tmp = os.path.join(WORK, b + '.ktx2'); files = j['files']
    while True:
        subprocess.run(['nice', KTX + '/bin/toktx', '--t2', '--encode', 'etc1s', '--clevel', str(j['c']), '--qlevel', str(j['q']), '--threads', '3', '--mipmap', '--levels', str(len(files)), '--assign_oetf', 'srgb', '--assign_primaries', 'srgb', tmp] + files, check=True, env=env)
        r = subprocess.run([KTX + '/bin/ktx', 'validate', tmp], env=env, capture_output=True, text=True)
        if 'error' not in r.stdout + r.stderr: break
        assert len(files) > len(j['files']) - 4, r.stdout; files = files[:-1]     # single-block levels must not compress larger than the level before (KTX2 level index rule): shorten the chain
    shutil.copyfile(tmp, j['out']); print(b, os.path.getsize(j['out']), 'levels', len(files), flush=True)

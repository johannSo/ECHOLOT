"""Raw recordings used by build_sfx.py. All from archive.org, CC0 1.0
(USC Cinema 'Red'/'Gold'/'Sunset Editorial' libraries and N. A. Judy's Designer's Choice UCS collection).
usage: python sources.py <download-dir> [name part ...]   (with parts: only matching files, the index is always complete)"""
import json, os, sys, urllib.parse, urllib.request, concurrent.futures as cf

WANT = {
 'GOLD_TAPE_08_09_10_11_Aircraft-Jets': ['G10-05', 'G10-06', 'G10-07', 'G10-08', 'G10-13', 'G08-26', 'G09-19'],
 'GOLD_TAPE_43_Seismic_Effects': ['G43-01', 'G43-03', 'G43-05', 'G43-08', 'G43-09', 'G43-11', 'G43-13', 'G43-15'],
 'GOLD_TAPE_55_56_Weather-Wind': ['G55-06', 'G55-10', 'G55-13', 'G56-14', 'G56-16', 'G56-18', 'G56-22', 'G56-23', 'G56-25', 'G56-26', 'G56-28', 'G56-29'],
 'GOLD_TAPE_27_Creaks': ['G27-01', 'G27-02', 'G27-03', 'G27-07', 'G27-11'],
 'Red_Library_Air_Industry': ['R17-01', 'R17-34', 'R17-35', 'R18-50', 'R28-07', 'R28-35', 'R28-37', 'R19-40'],
 'Red_Library_Creaks': ['R28-03', 'R26-05', 'R29-47'],
 'Red_Library_Metal': ['R16-30', 'R16-34', 'R16-35', 'R15-07', 'R16-42', 'R08-55', 'R17-14'],
 'Red_Library_Nature_Wind': ['R21-38', 'R22-15', 'R22-11', 'R27-28'],
 'Red_Library_Water_2': ['R23-30', 'R25-04', 'R23-43', 'R29-23', 'R23-36'],
 'Red_Library_Footsteps_1': ['R10-08', 'R10-10'],
 'Red_Library_Footsteps_2': ['R10-35', 'R10-45', 'R10-50', 'R10-42', 'R10-49'],
 'Red_Library_Footsteps_3': ['R11-01', 'R11-03', 'R11-22'],
 'Red_Library_Footsteps_4': ['R17-11', 'R19-18', 'R19-19'],
 'Red_Library_Communications': ['R18-11', 'R18-23'],
 'SSE_Library_AIR': ['Carbon dioxide', 'Steam or fire', 'Air nozzle'],
 'SSE_Library_COMMUNICATIONS': ['Shortwave', 'electronic wind', 'transistor'],
 'SSE_Library_MACHINES': ['Iron lung', 'ventilation', 'Oxygen', 'Respirator', 'exhaust fan', 'Generator', 'Elevator'],
 'SSE_Library_MECHANICAL': ['MECH'],
 'SSE_Library_MOTORS': ['TURBINE', 'generator'],
 'SSE_Library_ICE': ['ICE'],
 'SSE_Library_WATER': ['Slow river', 'STEAM', 'large water'],
 'SSE_Library_WEATHER': ['distant rolling', 'strong but dull', 'strong; distant'],
 'SSE_Library_DIRT_SAND': ['DIRT'],
 'SSE_Library_FOOTSTEPS': ['dirt trail'],
 'Designers-Choice-Collection-Ice': ['ICE'],
 'Designers-Choice-Collection-Cloth': ['Flag', 'Mitt', 'Swish', 'Glove Slap'],
 'Designers-Choice-Collection-Rocks': ['Stones'],
 'Designers-Choice-Collection-Snow': ['SNOW'],
 'Designers-Choice-Collection-Water': ['Closed Lid', 'Cauldron', 'Glugs', 'Bubbling, Large', 'Swirling_'],
 'Designers-Choice-Collection-Machines': ['MACHPump', 'MACHElev', 'Handheld', 'Bathroom Fan', 'MACHFan-Samsung Galaxy Smartphone, MCU_Large', 'Servo', 'Pile Driver'],
 'Designers-Choice-Collection-Metal': ['Valve Squeaks', 'Clang, Dull', 'Bong', 'Giant Tub', 'Air Conditioner', 'Movements', 'Stake, Hammer'],
 'Designers-Choice-Collection-Computers': ['M185 Mouse, Clicking', 'PC Turns', 'Caps', 'USB'],
}

def main(out, only=()):
    os.makedirs(out, exist_ok=True); jobs = []; index = []
    for item, pats in WANT.items():
        m = json.load(urllib.request.urlopen(f'https://archive.org/metadata/{item}', timeout=60))
        assert 'publicdomain/zero' in (m['metadata'].get('licenseurl') or ''), item
        for f in m['files']:
            n = f['name']
            if f['source'] != 'original' or not n.lower().endswith(('.wav', '.mp3', '.aif')): continue
            if any(p in n for p in pats):
                url = f'https://archive.org/download/{item}/{urllib.parse.quote(n)}'
                loc = item.replace('_Library', '').replace('Designers-Choice-Collection', 'DC') + '__' + n.split('/')[-1].replace(' ', '_')
                jobs.append((url, os.path.join(out, loc), int(f['size'])))
                index.append(dict(file=loc, url=url, item=item))
    json.dump(index, open(os.path.join(out, 'index.json'), 'w'), indent=1)
    if only: jobs = [j for j in jobs if any(q in j[1] for q in only)]
    def get(j):
        url, p, s = j
        if os.path.exists(p) and os.path.getsize(p) == s: return 0
        for k in range(4):
            try:
                urllib.request.urlretrieve(url, p); return s
            except Exception as e: err = e
        print('FAIL', url, err); return 0
    with cf.ThreadPoolExecutor(6) as ex: tot = sum(ex.map(get, jobs))
    print(len(jobs), 'files', tot // 10**6, 'MB')
if __name__ == '__main__': main(sys.argv[1], sys.argv[2:])

"""docs/reference/INDEX.md from refs_meta.json. usage: 61_index.py <scratch> <project>"""
import sys, json, os
S,P=sys.argv[1:3]; M=json.load(open(S+'/refs_meta.json')); O=P+'/docs/reference/'; G={}
for m in M:
    if os.path.exists(O+m['file']): G.setdefault(m['file'].split('_')[0].split('.')[0],[]).append(m)
names=dict(moon='Mond',mercury='Merkur',venus='Venus',earth='Erde',mars='Mars',jupiter='Jupiter',io='Io',europa='Europa',ganymede='Ganymed',callisto='Kallisto',saturn='Saturn',enceladus='Enceladus',titan='Titan',uranus='Uranus',miranda='Miranda',neptune='Neptun',triton='Triton',sun='Sonne',suit='Raumanzug',ship='Schiff aussen',tiles='Hitzeschutz',cockpit='Cockpit')
L=['# Referenzfotos','','Nur zum Vergleich, nicht Teil des Spiels. Kopien auf max. 1600 px verkleinert (JPEG), sonst unveraendert.','']
for k,n in names.items():
    if k not in G: continue
    L+=[f'## {n}','','| Datei | Titel | Quelle | Urheber | Lizenz | Was man daran lernt |','|---|---|---|---|---|---|']
    for m in G[k]:
        c=lambda t:' '.join(str(t).split()).replace('|','/')
        L.append('| '+' | '.join([m['file'],c(m.get('title_fix') or m.get('title','')),m.get('url_fix') or m.get('url',''),c(m.get('credit_fix') or m.get('credit','NASA')),m.get('licence_fix') or m.get('licence',''),c(m['learn'])])+' |')
    L.append('')
open(O+'INDEX.md','w').write('\n'.join(L)); print(sum(map(len,G.values())),'files', set(f for f in os.listdir(O) if f.endswith('jpg'))-{m['file'] for m in M})

"""Copy woff2 fonts (SIL OFL) and write fonts.css. usage: 70_fonts.py <project>"""
import sys, os, shutil, glob
P=sys.argv[1]; O=P+'/public/assets/fonts/'; os.makedirs(O,exist_ok=True); css=[]
R={'latin':'U+0000-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+0304,U+0308,U+0329,U+2000-206F,U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD',
   'latin-ext':'U+0100-02BA,U+02BD-02C5,U+02C7-02CC,U+02CE-02D7,U+02DD-02FF,U+1E00-1E9F,U+1EF2-1EFF,U+2020,U+20A0-20AB,U+20AD-20C0,U+2113,U+2C60-2C7F,U+A720-A7FF'}
for fam,pk,ws in (('Barlow','barlow',(400,500,600)),('Barlow Condensed','barlow-condensed',(400,500,600)),('B612 Mono','b612-mono',(400,700))):
    for w in ws:
        for sub in ('latin','latin-ext'):
            f=f'{P}/node_modules/@fontsource/{pk}/files/{pk}-{sub}-{w}-normal.woff2'
            if not os.path.exists(f): continue
            n=os.path.basename(f); shutil.copy(f,O+n)
            css.append(f"@font-face{{font-family:'{fam}';font-style:normal;font-weight:{w};font-display:swap;src:url('./{n}') format('woff2');unicode-range:{R[sub]};}}")
    l=glob.glob(f'{P}/node_modules/@fontsource/{pk}/LICENSE*'); 
    if l: shutil.copy(l[0],O+f'LICENSE-{pk}.txt')
open(O+'fonts.css','w').write('/* SIL Open Font License 1.1 */\n'+'\n'.join(css)+'\n'); print(len(css))

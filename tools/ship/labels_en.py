"""Englische Beschriftung des Rumpfatlas: malt hulltex.py mit übersetzten Schriftzügen neu. KORMORAN, EXP-07, O2 und H2O bleiben.
usage: LANG_=de|en labels_en.py <work> <fontdir> <ao_hull.npy>   (im work vorhandene piece4096_lo*.npz sparen die erste Stufe: STAGES=up,planar,final)
Danach tools/labels/overlay.py mit hull_base.png beider Läufe."""
import os, sys; HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
T = {'STROM': 'POWER', 'RETTUNG': 'RESCUE', 'AUSSTIEG  HIER ÖFFNEN': 'EXIT  OPEN HERE', 'NOTENTRIEGELUNG: GRIFF 90° DREHEN': 'EMERGENCY RELEASE: TURN HANDLE 90°', 'RETTUNG: LUKE BACKBORD': 'RESCUE: HATCH ON PORT SIDE',
     'KEIN TRITT': 'NO STEP', 'ACHTUNG  STEUERDÜSEN': 'CAUTION  THRUSTERS', 'RADIATOR NICHT BERÜHREN': 'DO NOT TOUCH RADIATOR'}
if os.environ.get('LANG_') == 'de': T = {}
f = HERE + '/hulltex.py'; src = open(f).read(); a = '    F=font(sz,f); im=Image.new('; assert src.count(a) == 1
exec(compile(src.replace(a, '    t=T.get(t,t); F=font(sz,f); im=Image.new('), f, 'exec'), {'__name__': '__main__', '__file__': f, 'T': T})

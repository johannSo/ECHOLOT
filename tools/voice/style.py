"""Acting directions per line (VoxCPM2 style prefix, English works most reliably; never spoken aloud - checked by ASR)."""
DEF = {'lot': 'calm, unhurried, intimate and precise', 'falk': 'slow, calm pace, tired and warm, with natural pauses', 'johanna': 'soft, private, unhurried, a smile in the voice'}
A = {}
def s(ids, t):
    for i in ids.split(): A[i] = t
# LOT
s('m0_01 m0_05 m0_07 m1_03', 'calm, unhurried, dry understated humour')
s('m1_07 m1_08', 'quiet, attentive, slow, intrigued')
s('m2_04 m2_05', 'quiet, slow, astonished')
s('m3_04 m3_05', 'quiet, careful, slow, fascinated')
s('m4_01 m4_04 m4_06', 'quiet, slow, in awe')
s('m5_05 m5_06 m5_07 m5_08 m5_09', 'quiet, slow, in awe')
s('m5_10 m5_11', 'quiet, slow, tense')
s('m5_12 m5_13 m5_17 m5_18', 'gentle, slow, moved, very soft')
s('m6_01 m6_05 m6_06 m6_07', 'quiet, slow, fascinated, warm')
s('m7_05 m7_07', 'quiet, serious, unhurried')
s('m8_02 m8_03', 'very quiet, slow, listening, wistful')
s('m9_01 m9_02 m9_03', 'quiet, slow, solemn')
s('m9_04 m9_05 m9_06 m9_07 m9_08', 'quiet, slow, moved, warm')
s('m9_a1 m9_a2 m9_b1 m9_b2', 'quiet, slow, moved, tender')
s('m10_02 m10_03 m10_05', 'gentle, warm, relieved, slow')
s('bark_fuel bark_hard bark_crash bark_venus bark_sun bark_jump bark_photo bark_scan_life bark_callisto bark_mercury bark_gas', 'calm, dry understated humour')
s('bark_fast bark_slope bark_gear bark_o2 bark_far bark_earth', 'calm but firm, clear')
s('bark_touch bark_scan bark_scan2 bark_arrive bark_cruise bark_hatch bark_eva bark_fuel_ok bark_dark', 'calm, matter-of-fact, clear')
s('m1_b1 m3_f2 m3_b1 m6_f1 m7_b1', 'calm, clear, attentive, unhurried')
s('m1_b2 m1_f1 m1_f2 m4_l1 m7_b2 m7_b3 free_b1 free_b2', 'calm, dry understated humour')
s('m3_f1', 'quiet, alert, a little tense')
s('m3_f3', 'calm, relieved, unhurried')
s('bark_struck bark_jam', 'calm but firm, clear')
# Falk
s('m0_02 m0_08', 'warm, friendly, unhurried, dry humour, a little tired')
s('m0_03 m0_04', 'calm, matter-of-fact, unhurried, tired')
s('m1_10 m1_11', 'quiet, serious, slow, with natural pauses')
s('m2_06 m3_06', 'quiet, moved, smiling, slow, with natural pauses')
s('m5_19', 'quiet, slow, moved, with natural pauses')
s('m7_06', 'sober, sad, slow, tired, with natural pauses')
s('m8_06', 'soft, gentle, slow, caring')
s('m10_01', 'very soft, exhausted and happy, slow')
s('m10_a m10_b', 'quiet, slow, moved and amazed, with natural pauses')
# Johanna
s('m5_14', 'clear, calm dictation of a protocol, unhurried, slightly amused')
s('m5_15', 'soft, private, smiling, unhurried')
s('m5_16', 'very soft, tender, slow')
s('m8_04 m8_05 m10_04', 'soft, slow, warm, thoughtful, lower voice')
# Mannschaft (Zusatzzeilen für zwei bis vier Spieler)
s('m0_01_c m0_c1 m0_k m0_s m8_c2 m9_c1 bark_c_down bark_c_launch bark_c_leave bark_c_back', 'calm, unhurried, dry understated humour')
s('m0_c3', 'calm, clear countdown, unhurried, one number per second')
s('m1_c1', 'calm, clear, attentive, unhurried')
s('m5_08_c', 'quiet, slow, in awe')
s('m5_c1 m8_c1', 'calm, warm, unhurried')
s('m5_13_c m5_17_c', 'gentle, slow, moved, very soft')
s('m9_06_c m9_08_c m9_c2', 'quiet, slow, moved, warm')
s('m9_a1_c m9_c3 m9_c4 m9_c5', 'quiet, slow, moved, tender')
s('m10_05_c m10_c1 m10_k', 'gentle, warm, relieved, slow')
s('m1_k m1_s m8_k1 m8_k2 m3_k', 'quiet, private, slow, dry and warm')
s('m0_02_c m0_08_c', 'warm, friendly, unhurried, dry humour, a little tired')
s('m0_04_c m1_12_c m4_07_c', 'calm, matter-of-fact, unhurried, tired')
s('m2_06_c m3_08_c', 'quiet, moved, smiling, slow, with natural pauses')
s('m8_06_c', 'soft, gentle, slow, caring')
s('m10_01_c', 'very soft, exhausted and happy, slow')
s('m10_a_c m10_b_c', 'quiet, slow, moved and amazed, with natural pauses')
s('m0_r', 'soft, close, warm, dry motherly humour')
s('m1_r m8_r1 m8_r2 m10_r2', 'very quiet, close, slow, confiding, with natural pauses')
s('m2_s m10_s', 'warm, amused, unhurried, tired')
s('m8_s1 m8_s2', 'calm, reading a letter aloud, slow, warm')
s('m10_r1', 'clear, calm dictation of a protocol, unhurried')
# Retakes (seed > 0): German directions keep the first word from drifting into an English reading
DE = {'lot': 'ruhig, langsam, nah und leise, natürliche Pausen', 'falk': 'ruhig, langsam, müde und warm, mit Pausen', 'johanna': 'leise, langsam, privat, warm, mit Pausen'}
# Englisch: Falk und Johanna verlieren bei starken Regieworten ihre Stimme (Sprecherähnlichkeit .59 statt .70), daher nur leichte Färbung
EN = {'falk': 'same voice, calm, warm', 'johanna': 'same voice, soft, warm'}
EN_LINE = {}
for i in 'm1_10 m1_11 m2_06 m3_06 m5_19 m8_06 m10_01 m10_a m10_b'.split(): EN_LINE[i] = 'same voice, quiet, slow, warm'
EN_LINE['m7_06'] = 'same voice, sober, quiet, slow'
for i in 'm8_04 m8_05 m10_04'.split(): EN_LINE[i] = 'same voice, soft, slow, thoughtful'
for i in 'm2_06_c m3_08_c m10_01_c m10_a_c m10_b_c m1_r m8_r1 m8_r2 m10_r2 m8_s1 m8_s2'.split(): EN_LINE[i] = 'same voice, quiet, slow, warm'
EN_LINE['m3_f1'] = 'calm, clear, attentive'  # 'tense' verändert Lots Stimme
import os
def style(l, seed=0):
    if os.environ.get('VLANG', 'de') == 'en' and (l['id'] in EN_LINE or l['who'] in EN): return EN_LINE.get(l['id']) or EN[l['who']]
    return DE[l['who']] if seed and os.environ.get('VLANG', 'de') == 'de' else A.get(l['id'], DEF[l['who']])

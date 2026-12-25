"""Download reference photos (NASA Image Library) into docs/reference. usage: 60_refs.py <scratch> <project>"""
import sys, os, io, json, requests, concurrent.futures as cf
from PIL import Image
Image.MAX_IMAGE_PIXELS=None
S,P=sys.argv[1:3]; OUT=P+'/docs/reference/'; os.makedirs(OUT,exist_ok=True); C=S+'/refdl/'; os.makedirs(C,exist_ok=True)
items=json.load(open(os.path.dirname(os.path.abspath(__file__))+'/refs.json'))
def one(it):
    out,nid=it['file'],it['id']
    try:
        if not nid.startswith('http'):
            col=requests.get(f'https://images-assets.nasa.gov/image/{nid}/collection.json',timeout=60).json()
            meta=requests.get('https://images-api.nasa.gov/search',params=dict(nasa_id=nid),timeout=60).json()['collection']['items'][0]['data'][0]
            it['title']=meta['title']; it['credit']=meta.get('secondary_creator') or meta.get('photographer') or 'NASA/'+meta.get('center','')
            it['url']=f'https://images.nasa.gov/details/{nid}'; it['licence']='Public domain (NASA)'
            o=[u for u in col if '~orig' in u and u.lower().endswith(('jpg','png','jpeg','tif'))] ; l=[u for u in col if '~large' in u]
            u=(l or o)[0]
        else: u=nid
        fn=C+out
        if not os.path.exists(fn):
            r=requests.get(u.replace('http://','https://').replace(' ','%20'),timeout=180,headers={'User-Agent':'Mozilla/5.0'}); r.raise_for_status(); open(fn,'wb').write(r.content)
        im=Image.open(fn); im=im.convert('RGB') if im.mode!='I;16' else im
        if it.get('crop'): 
            w,h=im.size; a=it['crop']; im=im.crop((int(a[0]*w),int(a[1]*h),int(a[2]*w),int(a[3]*h)))
        im.thumbnail((1600,1600),Image.LANCZOS); im.save(OUT+out,quality=84,optimize=True); it['px']='%dx%d'%im.size
        return out,'ok',im.size,it.get('title','')[:60]
    except Exception as e: return out,'FAIL',repr(e)[:120]
with cf.ThreadPoolExecutor(5) as p:
    for r in p.map(one,items): print(*r)
json.dump(items,open(S+'/refs_meta.json','w'),ensure_ascii=False,indent=1)

"""Quick look at source rasters: prints shapes, writes small jpgs."""
import sys, numpy as np, tifffile, cv2
from PIL import Image
Image.MAX_IMAGE_PIXELS=None
for f in sys.argv[2:]:
    a = tifffile.imread(f) if f.endswith('.tif') else np.array(Image.open(f))
    print(f.split('/')[-1], a.shape, a.dtype, float(a.min()), float(a.max()))
    if a.ndim==3 and a.shape[0]==3: a=a.transpose(1,2,0)
    if a.dtype!=np.uint8: a=(255*(a-a.min())/(a.max()-a.min())).astype(np.uint8)
    if a.ndim==3: a=a[...,:3]
    im=Image.fromarray(a); im.thumbnail((1600,800)); im.convert('RGB').save(sys.argv[1]+'/'+f.split('/')[-1].rsplit('.',1)[0]+'.jpg')

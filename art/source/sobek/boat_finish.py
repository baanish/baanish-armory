"""Paint the developed half-girths of the shell, the cell covers and the antenna."""

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import gaussian_filter

from hydrofoil import MID, SCALE, STATIONS, SWATCH, OUT, section, atlas


def pixel(x):
    return round(1024+x*SCALE)


def array_finish():
    paint = np.asarray(Image.open(OUT/"array.png"))
    gold = (paint[:,:,0] > 150) & (paint[:,:,2] < 110)
    gold[:,paint.shape[1]//2:] = False
    spec = np.zeros((*gold.shape,4),dtype=np.uint8)
    spec[:,:,3] = 64
    spec[gold] = [192,0,0,140]
    Image.fromarray(spec).save(OUT/"array-metal.png")


def finish(sam=False):
    if not sam:
        array_finish()
    rng = np.random.default_rng(701)
    size = (2048,2048)
    def noise(width, height):
        seed = rng.standard_normal((height,width),dtype="f")
        return np.asarray(Image.fromarray(seed).resize(size,Image.Resampling.BICUBIC))

    grain = noise(2048,2048)
    wash = noise(57,48)
    salt = noise(510,490)
    scuff = noise(92,690)
    light = 1.4*wash+1.2*salt+grain*.93+scuff*.55
    rgb = np.array([59,61,65],dtype="f")+light[:,:,None]
    gloss = 103+wash*6+grain*3+scuff*3
    metal = np.full(size,9,dtype="f")
    depth = grain*.012+wash*.21
    groove = Image.new("L",size)
    gap = ImageDraw.Draw(groove)
    ink = Image.new("RGBA",size)
    pen = ImageDraw.Draw(ink)
    bump = Image.new("L",size)
    raised = ImageDraw.Draw(bump)
    print_map = Image.new("L",size)
    font = ImageFont.load_default

    def label(x,y,text,h,side=1,contrast=80):
        tile = Image.new("L",(h*len(text),h*2))
        ImageDraw.Draw(tile).text((1,0),text,fill=contrast,font=font(h))
        tile = tile.crop(tile.getbbox())
        tile = tile.transpose(Image.Transpose.FLIP_LEFT_RIGHT if side>0 else Image.Transpose.FLIP_TOP_BOTTOM)
        print_map.paste(tile,(int(x-tile.width/2),int(y-tile.height/2)))

    def hatch(cx,cy,w,h,r=8,tone=5):
        a,b = int(cx-w/2),int(cy-h/2)
        rect = (a,b,a+w,b+h)
        gap.rounded_rectangle(rect,r,outline=180,width=3)
        pen.rounded_rectangle(rect,r,fill=(119,120,121,tone*4))
        for u in (a+7,a+w-7):
            for v in (b+7,b+h-7):
                raised.ellipse((u-2,v-2,u+2,v+2),fill=170)
                pen.ellipse((u-1,v-1,u+1,v+1),fill=(42,40,39,170))
            gap.line((u-2,cy,u+2,cy),fill=160,width=3)

    rows = np.array([atlas(section(x)) for x in STATIONS])-MID
    cols = np.arange(2048)
    stations = np.array([pixel(x) for x in STATIONS])
    def offset(index):
        return np.interp(cols,stations,rows[:,index]).astype("f")
    crown,root,chine,foot = offset(2),offset(6),offset(15),offset(19)
    dist = np.abs(np.arange(1640,dtype="f")[:,None]-MID)
    sides = rgb[:1640]
    sides[dist>chine] -= [3,3,3]
    sides[(dist>crown)&(dist<root)] += [2,2,2]
    waterline = chine + (20+(.00795*(cols-1024)))*1.24
    wet = dist-waterline
    gloss[:1640] += 22*np.clip(wet/18,0,1)
    sides += ((4.5+2*salt[:1640]+wash[:1640])*np.exp(-((wet+scuff[:1640]*2)/10)**2))[:,:,None]
    sides -= (np.clip(wet/45,0,1)*(6+wash[:1640]))[:,:,None]
    for rail,level,spread in [(root,-5,5),(chine,6,3),(foot,-2,7),(crown,4,3)]:
        sides += ((level+scuff[:1640])*np.exp(-((dist-rail)/spread)**2))[:,:,None]

    shoulder = np.clip((dist-offset(9)+14)/12,0,1)*np.clip((chine+14-dist)/10,0,1)
    sides -= (.72*shoulder*light[:1640])[:,:,None]
    depth[:1640] *= 1-.85*shoulder
    joints = [-3.43,-2.90,-1.94,-.58,1.62,2.24,3.15,3.58,4.10]
    for i,station in enumerate(joints):
        x = pixel(station)
        width = 3 if i in (1,3,4,6) else 2
        gap.line((x,80,x,1560),fill=int(rng.integers(133,207)),width=width)
        end = pixel(joints[i+1]) if i+1<len(joints) else pixel(4.65)
        sides[:,x:end] += [1.8,-1,-2.4,1.2,-1.2,2.3,-2,1.7,-.6][i]*(1-shoulder[:,x:end,None])
        gloss[:1640,x:end] += [-10,4,9,-2,10,-8,6,-2,5][i]
        if i in (1,3,4,6):
            for y in range(MID-600,MID+611,29):
                raised.ellipse((x+5,y-2,x+9,y+2),fill=126)
                pen.ellipse((x+5,y-2,x+9,y+2),fill=(132,135,133,67))
                if rng.random()<.42:
                    pen.polygon([(x+8,y-1),(x+int(rng.integers(17,44)),y+2),(x+8,y+2)],fill=(138,131,115,29))

    gloss[:1640] += (82-gloss[:1640])*shoulder
    for s in (-1,1):
        def rail(start,end,path,shade,width):
            gap.line([(u,MID+s*int(path[u])) for u in range(pixel(start),pixel(end)+1)],fill=shade,width=width)
        rail(-3.43,4.10,chine+9,104,2)
        rail(-2.90,3.15,root-5,100,2)
        rail(-1.94,2.24,foot+12,122,2)
        x = pixel(.47)
        y = MID+s*184
        hatch(x,y,154,76,10,4)
        label(x,y,"POWER",10,s,61)
        hatch(pixel(2.64),MID+s*114,86,32,6,2)
        label(pixel(2.64),MID+s*114,"PUMP",9,s,64)
        x = pixel(-1.29)
        label(x,MID+s*133,"04",38,s,90)
        label(x,MID+s*159,"USV",13,s,78)
        for centre in (-3.09,3.81):
            u = pixel(centre)
            label(u,MID+s*36,"LIFT",10,s,137)
            pen.polygon([(u-5,MID+s*28),(u+5,MID+s*28),(u,MID+s*22)],fill=(198,159,84,211))
        for centre in (-2.47,2.68):
            u = pixel(centre)
            for j in range(-3,4):
                v = MID+s*int((root[u]+chine[u])/2)
                gap.line((u+j*8-2,v-8,u+j*8+2,v+8),fill=208,width=4)
                raised.line((u+j*8,v-8,u+j*8+4,v+8),fill=121,width=2)
    if sam:
        hatch(pixel(-.87),MID,91,110,10,3)
        hatch(pixel(2.69),MID,100,90,10,5)
        label(pixel(-.87),MID,"CTRL",12)
        label(pixel(2.69),MID,"DRIVE",12)
    else:
        hatch(pixel(-1.35),MID,156,115,12,3)
        hatch(pixel(2.63),MID,112,106,11,5)
        label(pixel(-1.35),MID,"CTRL",12)
        label(pixel(2.63),MID,"DRIVE",12)
    for x in (-3.09,3.81):
        u = pixel(x)
        pen.rounded_rectangle((u-25,MID-23,u+25,MID+23),7,fill=(36,36,38,125))
    for x in (-2.47,2.68):
        u = pixel(x)
        for s in (-1,1):
            y = MID+s*offset(-1)[u]
            gap.rounded_rectangle((u-58,y-34,u+58,y+34),14,outline=165,width=3)

    colors = [(63,65,68),(78,80,82),(24,25,27),(44,47,49),(31,33,34),
              (125,126,123),(93,96,97),(31,72,84),(17,35,43),(148,198,206),
              (52,55,58),(113,111,101),(36,39,44),(41,43,46),(161,124,68),(68,71,73)]
    for i,name in enumerate(SWATCH):
        area = np.s_[1650:1720,i*64:(i+1)*64]
        rgb[area] = colors[i]+light[area][:,:,None]*.52
        if name in ("brush","steel","bolt","blade"):
            metal[area],gloss[area] = 158,135
        if name in ("glass","shine","blue"):
            metal[area],gloss[area] = 67,209
        if name in ("well","seal","pad"):
            gloss[area] = 47
    pen.rounded_rectangle((47,1739,309,2001),23,fill=(81,83,85,199))
    raised.rounded_rectangle((68,1760,288,1980),19,fill=135)
    gap.rounded_rectangle((69,1761,287,1979),19,outline=124,width=5)
    for i in (-1,1):
        for j in (-1,1):
            x,y = 178+112*i,1870+112*j
            raised.ellipse((x-7,y-7,x+7,y+7),fill=255)
            pen.ellipse((x-6,y-6,x+6,y+6),fill=(155,157,151,142))
    label(178,1863,"KEEP CLEAR",17,contrast=101)
    pen.polygon([(161,1915),(195,1915),(178,1885)],fill=(181,141,80,172))
    pen.polygon([(167,1912),(189,1912),(178,1893)],fill=(76,78,80,255))
    for x in (1105,1535):
        for y in range(1760,1961,32):
            raised.ellipse((x-2,y-2,x+2,y+2),fill=230)
    label(1124,1856,"FWD",10)
    label(1515,1856,"AFT",10)

    joint = np.asarray(groove,dtype="f")/255
    soft = gaussian_filter(joint,1.3)
    grime = gaussian_filter(joint,6)
    head = gaussian_filter(np.asarray(bump,dtype="f")/255,.78)
    rgb -= ((soft*12+grime*24)*(1+wash*.13+salt*.08))[:,:,None]
    gloss += 12*head-17*soft-31*grime
    depth += -.54*soft-.10*grime+.35*head
    rgba = np.asarray(ink,dtype="f")
    rgb += (rgba[:,:,:3]-rgb)*(rgba[:,:,3:]/255)
    printed = np.asarray(print_map,dtype="f")
    rgb += printed[:,:,None]*.78
    gloss -= printed*.16
    dy,dx = np.gradient(depth)
    n = np.stack((-dx,dy,np.ones_like(dx)),axis=-1)
    n /= np.linalg.norm(n,axis=-1,keepdims=True)
    def image(a):
        return Image.fromarray(np.clip(a+.5,0,255).astype(np.uint8))
    def save(texture, suffix, scale=1):
        if sam:
            texture = texture.crop(tuple(i//scale for i in (640,740,1664,900)))
        texture.save(OUT/(("foil-sam" if sam else "foil")+suffix+".png"),compress_level=2)
    save(image(rgb),"")
    save(image(n*127.5+127.5),"-normal")
    spec = image(metal).resize((1024,1024))
    zero = Image.new("L",spec.size)
    save(Image.merge("RGBA",(spec,zero,zero,image(gloss).resize(spec.size))),"-metal",2)

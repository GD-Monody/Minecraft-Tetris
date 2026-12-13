"""32px Substrata materials. Original 16px pictograms serve as stamp masks."""
import numpy as np
from PIL import Image

Y,X = np.indices((32,32))
BASE = """
84939f a2b3bc 778593 51617b f4e9db c78476 c75e46 56afa9
966042 82be47 d37d56 624140 949285 686478 eec478 c59378 f7f0ce e0f5ff
298edb ff631d a6e438 bc6714 fff2a2
deb479 bb804a d49c64 d28a45 995733 47a052 ffb62d e03b34 b0613a ffb845
c1d2dc f6e5c2 dda342 f9e6cf a6e7ff b0d9e5 ff5064 3982ec 9a73e9
828b88 496380 70d5ed 397498
ed4950 ff892e ffd349 72bc4b 25b9a9 467bea 9c61dc f176ab 985636 92929a 393548 f2efe3
ffd043 91ab43 70808b f58a21 f58a21 d0dbde e38b59 bb805b 659883 38ad98
835028 e5dfcd 777886 dc5446 e2ae69 404054 6b4d54 c5dc85 69849a
""".split()

def finish(spec,face,index,stamp):
    name = spec['name']
    rng = np.random.default_rng(1701+3*index+face)
    def noise(w,h):
        return rng.normal(size=(32//h,32//w)).repeat(h,0).repeat(w,1)
    def rgb(code):
        return np.array(list(bytes.fromhex(code)),float)
    def cells(n,stretch=1):
        # Closest two seed distances give connected seams and stone bevels.
        dist = ((X[:,:,None]-rng.uniform(-3,35,n))/stretch)**2+(Y[:,:,None]-rng.uniform(-3,35,n))**2
        order = dist.argmin(2)
        a,b = np.sqrt(np.partition(dist,1,axis=2)[:,:,:2]).transpose(2,0,1)
        return b-a,rng.uniform(-1,1,n)[order]
    raw = np.asarray(stamp.resize((32,32),Image.Resampling.NEAREST))
    alpha = raw[:,:,3]
    mask = raw[:,:,:3].mean(2)
    mask -= np.median(mask)
    c = np.broadcast_to(rgb(BASE[index]),(32,32,3)).copy()
    grain = noise(2,2)*4+noise(4,4)*5
    tone = grain.copy()
    if name in ('stone','cobble','granite','gravel','soil','mud','slag','basalt'):
        n = dict(stone=14,cobble=23,granite=180,gravel=105,soil=68,mud=18,slag=48,basalt=16)[name]
        seam,h = cells(n,.48 if name=='basalt' else 1.3)
        tone += h*19
        if name in ('cobble','gravel','basalt','mud','slag'):
            tone += np.select([seam<.65,seam<1.3],[-42,14],0)
        if name=='slag':
            c[(seam<.7)&(grain>2)] = rgb('ff9444')
    elif name in ('marble','slate','sandstone','sand','clay','stone_smooth'):
        z = Y+X*(.72 if name=='marble' else .13)+1.6*np.sin(X*.22+Y*.21)+grain*.06
        tone += (np.floor(z/4)%3-1)*8
        if name=='sandstone':
            tone += np.select([Y%8==0,Y%8==1],[-45,20],0)
        if name=='marble':
            tone -= (z%19<1.4)*35
            c[z%19<.55] = rgb('cf9e65')
        elif name!='stone_smooth':
            tone += np.select([z%9<1,z%9<2],[-19,9],0)
    elif name=='fuel':
        # Broad amber currents with narrow, broken reflections on the oil film.
        a = X*np.pi/16
        z = Y + 1.45*np.sin(a+face*.48)+.62*np.cos(2*a+Y*np.pi/16)
        tone = grain*.25+np.floor(np.cos(z*np.pi/8)*3)*9
        c[z%16<5] = rgb('d98519')
        c[z%16<2] = rgb('eda12a')
        c[(z%16<1.2)&(np.cos(a*2+Y*.2)>.05)] = rgb('ffe28a')
        c[(z%16>12)&(z%16<14)] = rgb('99500f')
    elif name in ('water','acid','glow'):
        z = Y+2*np.sin(X*.24+Y*.21)+np.cos(X*.39-Y*.1)
        tone = grain*.4+np.floor(np.sin(z*.61)*3)*8
        c[(z%10<1.3)&(X%13<9)] = rgb(dict(water='89ecff',acid='efff81',glow='ffffff')[name])
        if name=='acid':
            for x,y,r in [(7,8,3),(22,18,5),(9,26,2),(25,5,2)]:
                d = np.hypot(X-x,Y-y)
                tone += np.select([d<r-1,d<r],[-33,63],0)
    elif name=='lava':
        seam,h = cells(16,1.2)
        c[seam<1.6] = rgb('ffb21e')
        c[seam<.68] = rgb('fff582')
        tone += h*15-45*(seam>3.5)
    elif name in ('ice','crystal','foil','frosted','stained_red','stained_blue','glass'):
        z = X+Y*.76
        tone = np.select([z%22<3,z%22<5,z%22<6],[52,0,32],0)+grain*.32
        if name in ('crystal','ice','foil'):
            seam,h = cells(18,.75)
            tone += 36*h+28*(seam<.55)
        if name=='glass':
            alpha = np.select([np.minimum.reduce([X,Y,31-X,31-Y])<2,tone>25],[200,130],39)
    elif name in ('log','oak_log','plank'):
        z = X+1.7*np.sin(Y*.21+X*.29)
        if name=='plank':
            z = Y+.6*np.sin(X*.28+Y*.28)
            tone += np.select([Y%8==0,Y%8==1,(X+13*(Y//8))%27==0],[-57,22,-35],0)
        elif face!=1:
            z = np.maximum(abs(X-14),abs(Y-16))+.07*grain
            c[:] = rgb('e6af6a')
            tone -= 45*(z>12)
        tone += np.round(np.cos(z*1.58)*2)*9
    elif name=='grass' or name=='leaf':
        seam,h = cells(70,.85)
        tone += h*24+15*(seam<.7)
        if name=='grass' and face:
            edge = 9+np.floor(1.5*np.sin(X*.7)+np.sin(X*.31))
            soil = (Y>edge)|(face==2)
            c[soil] = rgb('996342')
            tone -= 34*((Y==edge+1)&(face==1))
    elif name in ('brick','tile'):
        u,v = (X+8*(Y//8))%16,Y%8
        if name=='tile':
            u,v = X%16,Y%16
        tone += np.select([(u==0)|(v==0),(u==1)|(v==1)],[-46,25],0)
        tone += np.sin((X+8*(Y//8))//16+Y//8*5)*11
        if name=='brick':
            c[(u==0)|(v==0)] = rgb('ffe7b5')
    elif name=='lamp':
        d = np.maximum(abs(X-15.5),abs(Y-15.5))
        c[d>12] = rgb('92512d')
        c[d<10] = rgb('ffde6d')
        c[d<6] = rgb('fffbc4')
        tone = grain*.53-38*((d==12.5)|(d==9.5))
    elif name in ('hazard','explosive','fuse'):
        c[(X+Y)%16<8] = rgb('353044' if name=='hazard' else '9a2037')
        if name=='fuse':
            c[:] = rgb('934739')
            c[abs(Y-16)<5] = rgb('48283c')
            c[abs(Y-16)<3] = rgb('ff9933')
            c[Y==16] = rgb('ffed94')
        if name=='explosive':
            d = abs(X-15.5)+abs(Y-15.5)
            c[d<=12] = rgb('502039')
            c[d<=10] = rgb('ffbc4c')
            c[(abs(X-15.5)<2)&(((Y>=10)&(Y<=16))|((Y>=19)&(Y<=21)))] = rgb('681e33')
    elif name.startswith('dye_'):
        tone = grain*.53+(((X+Y)//3)%2)*6
        d = abs(X-15.5)+abs(Y-15.5)
        tone += np.select([d<=3,d==8,d==9],[31,-26,18],0)
    elif name in ('salt','snow','ash','dust','lime') or name.endswith('_powder'):
        tone += noise(1,1)*6+noise(2,2)*9
        if name=='ash':
            tone = grain+noise(4,2)*11-22
            tone[(grain>12)&(Y%3==0)] += 68
        elif name.endswith('_powder'):
            tone += np.where(Y%8==0,-13,0)
            tone += np.where((X+Y)%9==0,14,0)
        if name in ('salt','snow'):
            for x,y in [(8,11),(24,20),(15,27)]:
                tone += 32*((abs(X-x)+abs(Y-y)<4)&((X==x)|(Y==y)))
    else:
        # Preserve gameplay symbols, with new metal highlights and raised edges.
        tone += mask*1.14
        if name in ('iron_block','quenched_steel','riveted_plate') or 'copper' in name:
            tone += np.round(np.sin((X+Y)*.23)*2)*9+noise(8,1)*3
        if name in ('hazard','explosive','observer','carved_pumpkin','structure_block'):
            c = .76*raw[:,:,:3]+.24*c
            tone = grain*.54+mask*.45
    rim = np.minimum.reduce([X,Y,31-X,31-Y])
    tone += np.select([rim==0,(Y==1)|(X==1),(Y==30)|(X==30)],[-34,25,-15],0)
    tone += [6,0,-11][face]
    # Cool shadows, warm highlights.
    color = c+tone[:,:,None]*[1.09,1,.82]
    return Image.fromarray(np.dstack((color,alpha)).clip(0,255).astype('uint8'))

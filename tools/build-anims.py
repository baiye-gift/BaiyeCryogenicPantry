"""Mechanically import generated sprites and export editable SCML/KAnim.
No artwork is repainted. Atlas boundaries use transparent padding; particles are simple runtime effects.
"""
from pathlib import Path
from PIL import Image, ImageDraw
import argparse, math, os, subprocess, tempfile, shutil, xml.etree.ElementTree as E

ROOT=Path(__file__).resolve().parents[1]
SOURCE=ROOT/'art/source'
SHEET=Image.open(SOURCE/'future-pantry-parts-oni-v3.png').convert('RGBA')
RECTS=[(55,0,400,480),(403,80,742,474),(742,175,1037,470),(1040,230,1415,445),
       (125,510,346,746),(485,473,644,766),(765,567,1014,706),(1135,520,1335,752),
       (122,771,308,1086),(459,771,646,1086),(796,771,982,1086),(1135,771,1323,1086)]

def crop(index,size):
    im=SHEET.crop(RECTS[index]);box=im.getchannel('A').getbbox()
    if not box: raise ValueError('Empty component')
    return im.crop(box).resize(size,Image.Resampling.LANCZOS)

def part(name,x,y,s=100/256,**kw):
    return (name,dict(x=x,y=y,scale_x=kw.pop('scale_x',s),scale_y=s,**kw))

class Animation:
    def __init__(self,name):
        self.name=name;self.source=SOURCE/name;self.source.mkdir(parents=True,exist_ok=True)
        self.dest=ROOT/'anim/assets'/name;self.dest.mkdir(parents=True,exist_ok=True)
        self.sprites={};self.clips={}
    def sprite(self,name,im):
        im.save(self.source/(name+'.png'));self.sprites[name]=im
    def clip(self,name,frames):self.clips[name]=frames
    def compile(self,exe):
        root=E.Element('spriter_data',scml_version='1.0',generator='BaiyeCryogenicPantry',generator_version='0.1.0')
        folder=E.SubElement(root,'folder',id='0');ids={}
        for n,(name,im) in enumerate(self.sprites.items()):
            ids[name]=n;E.SubElement(folder,'file',id=str(n),name=name+'.png',width=str(im.width),height=str(im.height),pivot_x='.5',pivot_y='.5')
        entity=E.SubElement(root,'entity',id='0',name=self.name)
        for n,(name,frames) in enumerate(self.clips.items()):
            anim=E.SubElement(entity,'animation',id=str(n),name=name,length=str(len(frames)*50),interval='50',looping=str(not name.startswith('door')).lower())
            main=E.SubElement(anim,'mainline');timelines={}
            for f,parts in enumerate(frames):
                key=E.SubElement(main,'key',id=str(f),time=str(f*50))
                for z,(sprite,attrs) in enumerate(parts):
                    if sprite not in timelines:timelines[sprite]=E.SubElement(anim,'timeline',id=str(len(timelines)),name=sprite)
                    tl=timelines[sprite];kid=str(len(tl.findall('key')))
                    tk=E.SubElement(tl,'key',id=kid,time=str(f*50),curve_type='instant')
                    E.SubElement(tk,'object',folder='0',file=str(ids[sprite]),**{k:str(round(v,6)) for k,v in attrs.items()})
                    E.SubElement(key,'object_ref',id=str(z),timeline=tl.attrib['id'],key=kid,z_index=str(z))
        E.indent(root);path=self.source/(self.name+'.scml');E.ElementTree(root).write(path,encoding='utf-8',xml_declaration=True)
        env=os.environ.copy();env['DOTNET_ROLL_FORWARD']='Major'
        # Import only files referenced by this SCML, never stale artwork.
        with tempfile.TemporaryDirectory() as temp:
            for sprite in self.sprites:shutil.copyfile(self.source/(sprite+'.png'),Path(temp)/(sprite+'.png'))
            staged=Path(temp)/path.name
            shutil.copyfile(path,staged)
            subprocess.run([exe,'kanim',str(staged),'-o',str(self.dest)],env=env,check=True)
    def render(self,parts,width=200,height=300,pixels=2):
        out=Image.new('RGBA',(round(width*pixels),round(height*pixels)))
        for name,a in parts:
            im=self.sprites[name];im=im.resize((max(1,round(im.width*a.get('scale_x',1)*pixels)),max(1,round(im.height*a.get('scale_y',1)*pixels))),Image.Resampling.LANCZOS)
            im=im.rotate(a.get('angle',0),expand=True,resample=Image.Resampling.BICUBIC)
            x=round((a['x']+width/2)*pixels-im.width/2);y=round((height-a['y'])*pixels-im.height/2)
            out.alpha_composite(im,(x,y))
        return out

def build(exe):
    a=Animation('baiye_cryogenic_pantry')
    subprocess.run(['pwsh','-NoProfile','-File',str(ROOT/'tools/pack-panels.ps1')],check=True)
    # Coordinates in source pixels; only the door group foreshortens at the hinge.
    centers={'body':(544,744),'door':(466,685),'hinges':(217,676),
             'stock3':(427,530),'stock2':(433,683),'stock1':(441,820),'frost':(431,682),
             'rotor':(559,1205),'guard':(559,1205),'nozzle':(876,831),
             'liquid':(879,602),'bottle':(870,970),'status':(480,224)}
    for n in centers:
        with Image.open(a.source/(n+'_0.png')) as im:a.sprites[n+'_0']=im.convert('RGBA')
    with Image.open(a.source/'level0_0.png') as im:lamp=im.convert('RGBA')
    for i in range(4):
        name='level'+str(i);centers[name]=(624+i*29,181);a.sprite(name+'_0',lamp)
    dot=Image.new('RGBA',(10,10));ImageDraw.Draw(dot).ellipse((1,1,8,8),outline=(225,255,255,240),width=2)
    for n in range(3):a.sprite('bubble'+str(n)+'_0',dot)
    def parts(frame,state):
        t=frame/40
        open_door=state.startswith('door')
        mode=state.split('_')[-1] if '_' in state else state
        spinning=mode in ('cooling','combined')
        pumping=mode in ('processing','combined')
        slide=1-.43*math.sin(math.pi*frame/19)**2 if open_door else 1
        def at(name,dx=0,dy=0,hinged=False,**kw):
            x,y=centers[name]
            if hinged:
                x=215+(x-215)*slide
                kw['scale_x']=.43*slide
            return part(name+'_0',(x+dx-544)*.215,(1428-y-dy)*.215,s=.43,**kw)
        p=[at('body'),at('rotor',angle=t*360 if spinning else 0),at('guard')]
        p.extend(at(n) for n in ('stock1','stock2','stock3'))
        p.extend(at(n,hinged=True) for n in ('door','frost'))
        p.append(at('hinges'))
        if mode not in ('broken','off'):p.append(at('status'))
        p.extend(at('level'+str(n)) for n in range(4))
        p += [at('nozzle',dy=9*math.sin(t*4*math.pi) if pumping else 0),at('bottle')]
        if pumping:
            p.append(at('liquid'))
            for n in range(3):
                p.append(part('bubble'+str(n)+'_0',72+(-1 if n%2 else 1)*3,167+((t+n/3)%1)*21,s=.34))
        return p
    for state in ('off','idle','preserved','cooling','processing','combined','broken','door','door_off','door_cooling','door_processing','door_combined'):
        count=20 if state.startswith('door') else 40 if state in ('cooling','processing','combined') else 1
        a.clip(state,[parts(n,state) for n in range(count)])
    for state in ('place','on'):a.clip(state,[[p for p in parts(0,'idle') if not p[0].startswith(('stock','level','frost','bottle'))]])
    preview=a.render(parts(0,'combined'));preview.save(ROOT/'art/pantry-preview.png')
    empty=[p for p in parts(0,'off') if not p[0].startswith(('stock','level','frost','bottle'))]
    a.render(empty).save(ROOT/'art/empty-preview.png')
    a.render(parts(9,'door_combined')).save(ROOT/'art/open-preview.png')
    icon=Image.new('RGBA',(128,128));icon.alpha_composite(a.render(parts(0,'idle'),pixels=.36),(28,1))
    a.sprite('ui_0',icon);a.clip('ui',[[part('ui_0',0,0,s=1)]])
    a.compile(exe)
    for state in ('processing','cooling','door_combined','combined'):
        images=[a.render(f,pixels=1.4) for f in a.clips[state]]
        images[0].save(ROOT/'art'/(state+'-preview.gif'),save_all=True,append_images=images[1:],duration=50,loop=0,disposal=2)
    b=Animation('baiye_pantry_drinks')
    for n,id in enumerate(('BaiyeChilledSoda','BaiyeBerrySoda','BaiyePepperSoda','BaiyeEnergySoda')):
        name='drink'+str(n)+'_0';b.sprite(name,crop(8+n,(64,112)));b.clip(id,[[part(name,0,0,s=.32)]])
    b.clip('object',b.clips['BaiyeChilledSoda']);b.sprite('ui_0',b.sprites['drink0_0']);b.clip('ui',[[part('ui_0',0,0,s=.32)]]);b.compile(exe)
    print('PASS: original art imported, 15 building clips and 6 drink clips exported; previews are compositing, not Unity screenshots.')

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--kanimal',required=True);build(p.parse_args().kanimal)

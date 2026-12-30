# Offline, geometry-only study. Same 16U origin as the WPF hit targets.
import bpy as b, math as m, os,sys
from mathutils import Vector
from pathlib import Path
root=Path(__file__).parent
b.ops.wm.read_factory_settings(use_empty=True)
s=b.context.scene
silver='--' in sys.argv and 'hero3' in sys.argv[sys.argv.index('--')+1:]
s.render.engine='CYCLES'
s.cycles.samples=8
s.cycles.use_denoising=True
s.cycles.max_bounces=3
s.cycles.diffuse_bounces=1
s.cycles.glossy_bounces=2
s.cycles.transparent_max_bounces=5
s.render.threads_mode='FIXED'
s.render.threads=18
s.render.film_transparent=True
s.render.resolution_x=1620
s.render.resolution_y=684
s.render.resolution_percentage=100
s.render.image_settings.file_format='PNG'
s.render.image_settings.color_mode='RGBA'
s.view_settings.view_transform='AgX'
s.view_settings.look='AgX - Medium High Contrast'
s.world=b.data.worlds.new('Softbox')
s.world.color=(.15,.17,.2)
cam=b.data.cameras.new('Product')
c=b.data.objects.new('Camera',cam)
s.collection.objects.link(c)
s.camera=c
cam.type='ORTHO';cam.ortho_scale=18
def view(top=False):
 c.location=(0,0,32) if top else (-3.45,-30,31)
 c.rotation_euler=(Vector((0,0,0))-c.location).to_track_quat('-Z','Y').to_euler()
view()
def light(pos,w,p,col):
 d=b.data.lights.new('Softbox','AREA');d.energy=p;d.color=col;d.shape='RECTANGLE';d.size=w;d.size_y=w*.29
 o=b.data.objects.new('Light',d);s.collection.objects.link(o);o.location=pos;o.rotation_euler=(-Vector(pos)).to_track_quat('-Z','Y').to_euler()
light((-7,-3,12),11,1250,(.88,.93,1))
light((4,6,6),13,430,(.85,.9,1))
light((10,-4,3),6,480,(.8,.86,1))
light((-12,1,2),7,410,(1,.97,.94))
def mat(name,col,metal=0,rough=.35,alpha=1,lit=0):
 a=b.data.materials.new(name);a.use_nodes=True;n=a.node_tree.nodes.get('Principled BSDF')
 for k,v in [('Base Color',(*col,1)),('Metallic',metal),('Roughness',rough),('Alpha',alpha),('Emission Strength',lit),('Emission Color',(*col,1))]:n.inputs[k].default_value=v
 return a
dark=mat('Carbon',(.009,.011,.014),.56,.25)
rim=mat('Anodized',(.044,.05,.061),.78,.25)
al=mat('Aluminium',(.18,.195,.21),.8,.28)
inner=mat('Inner',(.004,.005,.006),0,.59)
rubber=mat('Pads',(.028,.029,.032),0,.82)
smoke=mat('Smoke',(.018,.016,.021),.24,.22,.68)
# Milk-white scattering in the top skin only. Keep the lower walls smoked.
topglass=mat('Frosted crystal top',(.060,.064,.071),.08,.39,.80)
nt=topglass.node_tree
bs=nt.nodes.get('Principled BSDF')
tex=nt.nodes.new('ShaderNodeTexCoord')
noise=nt.nodes.new('ShaderNodeTexNoise')
noise.inputs['Scale'].default_value=6.8
noise.inputs['Detail'].default_value=4
noise.inputs['Roughness'].default_value=.63
nt.links.new(tex.outputs['Object'],noise.inputs['Vector'])
cloud=nt.nodes.new('ShaderNodeValToRGB')
cloud.color_ramp.elements[0].position=.30
cloud.color_ramp.elements[0].color=(.022,.025,.029,1)
cloud.color_ramp.elements[1].position=.71
cloud.color_ramp.elements[1].color=(.133,.139,.151,1)
nt.links.new(noise.outputs['Fac'],cloud.inputs[0])
nt.links.new(cloud.outputs[0],bs.inputs['Base Color'])
frostlip=mat('Milk glass lip',(.115,.121,.135),.18,.32,.69)

black=mat('Soft black',(.009,.01,.012),.12,.57)
etch=mat('Ink',(.72,.745,.76),.22,.35)
faint=mat('Ink2',(.105,.119,.132),.1,.55)
switch=mat('Housing',(.12,.148,.17),.35,.25,.84)
stem=mat('Stem',(.36,.39,.43),.27,.28)
pcb=mat('PCB graphite',(.016,.025,.028),.29,.53)
red=mat('Diode',(1,.002,.004),0,.24,1,4)
redlow=mat('Lens',(.59,.0002,.001),.08,.31,1,1.2)
ring=mat('Light guide',(.42,.0003,.001),.11,.34,.68,1.6)
cl={}
def layer(n):
 global col
 col=b.data.collections.new(n);s.collection.children.link(col);cl[n]=col
def obj(mesh,x,y,z):
 ob=b.data.objects.new(mesh.name,mesh);col.objects.link(ob);ob.location=(x,y,z);return ob
cache={}
def shape(x,y,z,w,d,h,ma,rad=.04,taper=0,top=None,slant=0):
 key=(round(w,4),d,h,ma,rad,taper,top,slant)
 if key in cache:return obj(cache[key],x,y,z)
 vs=[];fs=[];n=24
 for dz,shrink,rr in [(0,.022,rad),(min(h*.18,.025),0,rad),(h-min(h*.2,.035),taper,rad),(h,taper+min(.03,h*.2),rad)]:
  a=w/2-shrink;b0=d/2-shrink;r=min(rr,a*.9,b0*.9)
  for i in range(4):
   for j in range(6):
    ang=(i+j/5)*m.pi/2
    xx=(a-r)*(1 if i in (0,3) else -1)+r*m.cos(ang)
    yy=(b0-r)*(1 if i<2 else -1)+r*m.sin(ang)
    vs.append((xx,yy,dz+slant*yy*dz/h))
 for k in range(3):
  for i in range(n):
   a=k*n+i;q=k*n+(i+1)%n;fs.append((a,q,q+n,a+n))
 fs+=[tuple(reversed(range(n))),tuple(range(3*n,4*n))]
 me=b.data.meshes.new(ma.name);me.from_pydata(vs,[],fs);me.materials.append(ma)
 if top:me.materials.append(top);me.polygons[-1].material_index=1
 cache[key]=me;return obj(me,x,y,z)
font=b.data.fonts.load('C:/Windows/Fonts/arialbd.ttf')
symbol=b.data.fonts.load("C:/Windows/Fonts/seguisym.ttf")
def text(t,x,y,z,sz,ma,angle=0):
 if t in ("←","↑","↓","→"):
  # Vector arrows keep a legible stem in the side legends.
  a=["→","↑","←","↓"].index(t)*m.pi/2
  pts=[]
  for u,v in [(-.55,-.075),(.20,-.075),(-.035,-.30),(.08,-.40),(.54,0),(.08,.40),(-.035,.30),(.20,.075),(-.55,.075)]:
   q=sz*(u*m.sin(a)+v*m.cos(a))
   pts.append((sz*(u*m.cos(a)-v*m.sin(a)),q*m.cos(angle),q*m.sin(angle)))
  me=b.data.meshes.new('Arrow');me.from_pydata(pts,[],[tuple(range(9))]);me.materials.append(ma)
  obj(me,x,y,z);return
 f=b.data.curves.new('Legends','FONT');f.body=t;f.font=symbol if t in ("←","↑","↓","→") else font;f.align_x='CENTER';f.align_y='CENTER';f.size=sz;f.materials.append(ma)
 o=obj(f,x,y,z);o.rotation_euler[0]=angle
keys=[]
for ln in (root/'keys.tsv').read_text(encoding='utf-8-sig').splitlines():
 k,x,y,w=ln.split('|');w=float(w);keys.append((k,float(x)+w/2-8,2-float(y),w))
assert len(keys)==67
layer('shell')
shape(0,0,-.61,16.62,5.85,.53,dark,.16)
shape(0,0,-.12,16.6,5.83,.14,rim,.14)
shape(0,0,.015,16.08,5.1,.02,inner,.12)
for x in (-8.18,8.18):
 shape(x,0,-.51,.27,5.94,.7,dark,.063)
 shape(x,0,.181,.22,5.87,.016,rim,.04)
shape(0,2.716,0,16.12,.44,.2,rim,.05)
shape(0,-2.69,-.07,16.12,.33,.19,rim,.04)
shape(0,-2.913,-.49,15.98,.065,.42,inner,.02)
shape(0,2.926,-.28,15.8,.03,.11,inner,.01)

text("A U R O R A    6 5",6.72,2.71,.204,.19,etch)
layer('foam')
shape(0,0,0,15.94,5.01,.125,rubber,.13)
shape(0,0,.126,15.9,4.97,.024,inner,.1)
for _,x,y,w in keys: shape(x,y,.148,.57,.52,.008,rubber,.08)
layer('pcb')
shape(0,0,.145,16,5,.099,pcb,.13)
for k,x,y,w in keys:
 shape(x,y,.245,.29,.25,.052,inner,.03)
 shape(x,y-.33,.245,.235,.126,.063,al,.02)
 shape(x,y-.33,.305,.16,.095,.025,red,.02)
layer('plate')
# Offset bars make real openings without a material claim.
for y in range(6):shape(0,y-2.5,.30,16.04,.195,.13,rim,.035)
for k,x,y,w in keys:
 for sign in (-1,1):
  d=(w-.71)*.5
  shape(x+sign*(.355+d/2),y,.302,d+.004,.827,.128,rim,.019)
shape(4.75,-2,.302,.5,.83,.128,rim,.018)
layer('switch')
for k,x,y,w in keys:
 shape(x,y,.29,.69,.69,.27,inner,.063)
 shape(x,y,.53,.74,.74,.10,switch,.064)
 shape(x,y,.62,.58,.57,.16,switch,.054,.06)
 shape(x,y,.77,.29,.29,.05,dark,.14)
 for a,d in [(.27,.08),(.08,.27)]:shape(x,y,.80,a,d,.13,stem,.017)
 shape(x,y-.337,.53,.29,.12,.06,red,.028)
layer('glow')
for k,x,y,w in keys:
 shape(x,y,.557,w-.091,.924,.047,ring,.10)
 shape(x,y,.586,w-.14,.85,.017,inner,.076)
# R2 visual approximation for the confirmed profile family. Heights in U
# are design parameters, not measurements of this particular keyboard.
base=.605
def profile(y):
 return [(.526,-.09),(.51,-.064),(.518,.015),(.543,.077),(.576,.125)][int(y)+2]
def surface(k,w,x,y):
 if k=='SPACE':return .025*(1-(y/.35)**2)
 return .038*(x/(w/2-.154))**2-.038
def capmesh(x,y,w,k,h,slant,mode):
 # Rounded, slightly tapered skirt and a gridded cylindrical scoop.
 nx,ny=max(16,int(w*10)),16
 vs=[];fs=[]
 edge=[(i,0) for i in range(nx)]+[(nx,j) for j in range(ny)]+[(i,ny) for i in range(nx,0,-1)]+[(0,j) for j in range(ny,0,-1)]
 def point(i,j,a,d,r):
  u=(i/nx*2-1)*a;v=(j/ny*2-1)*d
  p=max(0,abs(u)-a+r);q=max(0,abs(v)-d+r)
  dist=m.hypot(p,q)
  if dist>r:
   u-=m.copysign(p*(1-r/dist),u);v-=m.copysign(q*(1-r/dist),v)
  return u,v
 rings=[(.012,0,.056),(0,.018,.061),(.003,.060,.064),(.060,h*.61,.077),(.092,h-.077,.085),(.103,h-.035,.089),(.118,h-.012,.088),(.143,h,.085)]
 for shrink,z,r in rings:
  for i,j in edge:
   u,v=point(i,j,w/2-.028-shrink,.471-shrink,r)
   vs.append((u,v,z+v*slant*z/h+surface(k,w,u,v)*max(0,(z/h-.68)/.32)))
 n=len(edge)
 for l in range(len(rings)-1):
  for i in range(n):
   a=l*n+i;t=l*n+(i+1)%n;fs.append((a,t,t+n,a+n))
 fs.append(tuple(reversed(range(n))))
 rimlen=len(fs)
 ix={ij:(len(rings)-1)*n+i for i,ij in enumerate(edge)}
 for j in range(1,ny):
  for i in range(1,nx):
   u,v=point(i,j,w/2-.171,.328,.085)
   ix[(i,j)]=len(vs);vs.append((u,v,h+v*slant+surface(k,w,u,v)))
 for j in range(ny):
  for i in range(nx):
   fs.append(tuple(ix[a] for a in ((i,j),(i+1,j),(i+1,j+1),(i,j+1))))
 me=b.data.meshes.new('Sculpted '+k);me.from_pydata(vs,[],fs)
 me.materials.append(smoke if mode==0 else black)
 if mode==0:me.materials.append(topglass);me.materials.append(frostlip)
 for poly in me.polygons:
  poly.use_smooth=poly.index!=rimlen-1
  if mode==0 and poly.index>=rimlen:poly.material_index=1
  elif mode==0 and 6*n<=poly.index<7*n:poly.material_index=2
 obj(me,x,y,base)
if silver:
 # Horizontal grain on rails, satin sides and unprinted tops.
 black=mat('Ivory white',(.78,.754,.698),.015,.48)
 dark=mat('Silver sides',(.48,.481,.477),.79,.29)
 rim=mat('Brushed aluminium',(.71,.702,.669),.77,.31)
 nt=rim.node_tree
 uv=nt.nodes.new('ShaderNodeTexCoord')
 vec=nt.nodes.new('ShaderNodeVectorMath');vec.operation='MULTIPLY'
 vec.inputs[1].default_value=(.32,109,64)
 grain=nt.nodes.new('ShaderNodeTexNoise');grain.inputs['Scale'].default_value=1.0
 grain.inputs['Detail'].default_value=1.5
 ramp=nt.nodes.new('ShaderNodeValToRGB')
 ramp.color_ramp.elements[0].color=(.15,.145,.14,1)
 ramp.color_ramp.elements[1].color=(.93,.91,.85,1)
 nt.links.new(uv.outputs['Object'],vec.inputs[0])
 nt.links.new(vec.outputs[0],grain.inputs[0])
 nt.links.new(grain.outputs['Fac'],ramp.inputs[0])
 nt.links.new(ramp.outputs[0],nt.nodes.get('Principled BSDF').inputs['Base Color'])
 for ob in cl['shell'].objects:
  for slot in ob.material_slots:
   if slot.material.name=='Carbon':slot.material=dark
   elif slot.material.name=='Anodized':slot.material=rim
   elif slot.material.name=='Ink':slot.material=al
 light((0,-8,9),14,265,(1,.96,.9))
 light((-4,9,10),11,820,(1,.99,.95))
 # Keep the engraving visible above the top row from the shared overview camera.
 for ob in cl['shell'].objects:
  if ob.type=='FONT': ob.location.y=2.82
 s.cycles.samples=12
for mode in range(4 if silver else 3):
 layer('cap'+str(mode))
 for k,x,y,w in keys:
  h,tilt=profile(y)
  if mode==0:
   shape(x,y,.69,w-.25,.684,.08,redlow,.09,.04)
   shape(x,y-.32,.762,w-.33,.105,.058,ring,.03)
  capmesh(x,y,w,k,h,tilt,mode)
  label={'SPACE':'A U R O R A   V 2','BACK':'BACKSPACE','←':'◀','→':'▶','↑':'▲','↓':'▼'}.get(k,k)
  if k in ('←','→','↑','↓'):
   label=k
  if mode==0:
   if k=="ESC":label="IPI"
   if k in "1234567890" and len(k)==1:label=k+" "+"!@#$%^&*()"["1234567890".index(k)]
   if k=="SPACE":label="AURORA V2"
  if mode==3:
   if k in '1234567890' and len(k)==1: label=k+' '+ '!@#$%^&*()'['1234567890'.index(k)]
   if k=='SPACE': shape(x,y-.43,base+h-.207,.57,.012,.023,red,.003)
   else: text(label,x,y-.439,base+h-.148-tilt*.35,.156 if len(label)>2 else .192,red,m.pi/2-.205)
  elif mode==1:
   text(label,x,y-.404,base+h-.145-tilt*.35,.174 if len(label)>2 else .22,red,m.pi/2-.205)
  else:
   off=.09 if k!='SPACE' and mode==0 else 0
   text(label,x,y+off,base+h+tilt*off+surface(k,w,0,off)+(.033 if len(label)>2 else .016),.27 if k=="SPACE" else .206 if len(label)>2 else .316,etch if mode==0 else faint,m.atan(tilt))
# Irregular inclusions visible in the customer photo. One batch for every cap.
import random
random.seed(49)
col=cl['cap0']
shards=[mat('Crystal',a,.44,.22,k) for a,k in [((.02,.006,.009),.45),((.19,.18,.19),.24),((.46,.43,.44),.21),((.018,.016,.018),.4)]]
shards.append(mat('Red reflection',(.87,.002,.005),.1,.34,.55,1.4))
# Pale inclusions near the top surface. The side reflections retain their own materials.
shards.append(mat('Translucent frost',(.58,.61,.64),.18,.34,.55))
vs=[];fs=[];ids=[]
for k,x,y,w in keys:
 h,tilt=profile(y)
 for j in range(int(w*65)):
  dx=random.uniform(-w/2+.236,w/2-.236)
  dy=random.uniform(-.264,.264)
  r=random.uniform(.015,.092)
  ang=random.uniform(0,6.28)
  ids.append(random.choice([0,1,1,2,5,3,3,4] if dy<-.05 else [0,0,1,1,2,5,3,3]))
  fs.append(tuple(range(len(vs),len(vs)+3)))
  for a in [ang,ang+1.4,ang+3.1]:
   yy=dy+r*.76*m.sin(a)
   xx=dx+r*m.cos(a)
   vs.append((x+xx,y+yy,base+.0018+h+tilt*yy+surface(k,w,xx,yy)+j*.000006))
 # Segmented red reflections on the sloping front skirt
 for j in range(int(w*63)):
  dx=random.uniform(-w/2+.19,w/2-.19)
  t=random.uniform(.125,.85)
  r=random.uniform(.017,.088)
  ang=random.uniform(0,6.28)
  ids.append(random.choice([0,0,1,2,3,3,4,4,4] if t<.55 else [0,0,1,1,2,3,3,4]))
  fs.append(tuple(range(len(vs),len(vs)+3)))
  for a in [ang,ang+1.1,ang+3.1]:
   u=max(.01,min(.99,t+r*1.9*m.sin(a)))
   yy=-.471+.091*u
   z=.04+(h-.116)*u
   vs.append((x+dx+r*m.cos(a),y+yy-.009-j*.000021,base+z+tilt*yy*z/h))
me=b.data.meshes.new("Inclusions")
me.from_pydata(vs,[],fs)
for a in shards:me.materials.append(a)
for face,idx in zip(me.polygons,ids):face.material_index=idx
obj(me,0,0,0)
def render(n,show,top=False):
 view(top)
 for name,co in cl.items():co.hide_render=name not in show
 s.render.filepath=str(root/'art'/(n+'.png'))
 b.ops.render.render(write_still=True)
a=sys.argv[sys.argv.index('--')+1:]
for name in a:
 if name=='model':
  view(False)
  for name,co in cl.items():
   co.hide_render=name not in ['shell','plate','switch','glow','cap0','foam','pcb']
   co.hide_viewport=co.hide_render
  s.render.filepath="//render/"
  for area in b.context.screen.areas:
   if area.type=='VIEW_3D':
    area.spaces.active.region_3d.view_perspective='CAMERA'
    area.spaces.active.overlay.show_overlays=False
    area.spaces.active.shading.color_type='MATERIAL'
  b.ops.wm.save_as_mainfile(filepath=str(root/'Moshuang.blend'),compress=True,relative_remap=False)
 elif name=='silverShell':render(name,['shell'])
 elif name.startswith('sample'):
  # Isolated A key from the same mesh, lit from a lower angle for profile review.
  try:
   x,y=next((x,y) for k,x,y,w in keys if k=='A')
   show=['cap'+name[-1],'glow']
   for n,co in cl.items():
    co.hide_render=n not in show
    if n in show:
     for ob in co.objects:
      ob.hide_render=ob.name!='Inclusions' and (abs(ob.location.x-x)>.42 or abs(ob.location.y-y)>.42)
   target=Vector((x,y,.86))
   c.location=target+Vector((1.8,-3,1.55))
   c.rotation_euler=(target-c.location).to_track_quat('-Z','Y').to_euler()
   cam.ortho_scale=1.72
   s.cycles.samples=24
   s.render.resolution_x=396;s.render.resolution_y=300
   # Inclusions are batched across the board. Keep the triangles of this key only.
   chips=b.data.objects['Inclusions']
   main=chips.data
   faces=[p for p in main.polygons if abs(p.center.x-x)<.46 and abs(p.center.y-y)<.5]
   subset=b.data.meshes.new("Sample")
   subset.from_pydata([tuple(main.vertices[i].co) for p in faces for i in p.vertices],[],[(3*j,3*j+1,3*j+2) for j in range(len(faces))])
   for ma in main.materials:subset.materials.append(ma)
   for p,q in zip(faces,subset.polygons):q.material_index=p.material_index
   chips.data=subset
   s.render.filepath=str(root/'art'/(name+'.png'))
   b.ops.render.render(write_still=True)
  finally:
   chips.data=main
   for co in cl.values():
    for ob in co.objects:ob.hide_render=False
   view(False);cam.ortho_scale=18
   s.cycles.samples=8;s.render.resolution_x=1620;s.render.resolution_y=684
 elif name.startswith('hero') or name.startswith('plan'):
  render(name,['shell','plate','switch','glow','cap'+name[-1]],name.startswith('plan'))
 elif name.startswith('cap'):render(name,[name,'glow'])
 else:render(name,[name])

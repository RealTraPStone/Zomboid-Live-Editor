const fs=require('node:fs');
const zlib=require('node:zlib');
const {parentPort}=require('node:worker_threads');
const MAX_FILE=64*1024*1024, WIDTH=192, HEIGHT=128;
const meshCache=new Map();

function readBounded(file){if(!file||fs.statSync(file).size>MAX_FILE)throw Error('Preview asset too large');return fs.readFileSync(file);}

function binaryFbx(buffer){
 const wide=buffer.readUInt32LE(23)>=7500, header=wide?25:13;
 const wanted=new Set(['Objects','Connections','Geometry','Model','C','Vertices','PolygonVertexIndex','LayerElementUV','UV','UVIndex','MappingInformationType','ReferenceInformationType']);
 function numberAt(offset){return wide?Number(buffer.readBigUInt64LE(offset)):buffer.readUInt32LE(offset);}
 function property(state){
   let p=state.p;const tag=String.fromCharCode(buffer[p++]);let value;
   if(tag==='L'){value=buffer.readBigInt64LE(p).toString();p+=8;}
   else if(tag==='I'){value=buffer.readInt32LE(p);p+=4;}
   else if(tag==='Y'){value=buffer.readInt16LE(p);p+=2;}
   else if(tag==='C'){value=buffer[p++];}
   else if(tag==='F'){value=buffer.readFloatLE(p);p+=4;}
   else if(tag==='D'){value=buffer.readDoubleLE(p);p+=8;}
   else if(tag==='S'||tag==='R'){const count=buffer.readUInt32LE(p);p+=4;if(count>MAX_FILE||p+count>buffer.length)throw Error('FBX property');value=tag==='S'?buffer.toString('utf8',p,p+count):null;p+=count;}
   else if('fdilbc'.includes(tag)){
     const count=buffer.readUInt32LE(p),encoding=buffer.readUInt32LE(p+4),length=buffer.readUInt32LE(p+8);p+=12;
     const stride=tag==='d'||tag==='l'?8:tag==='f'||tag==='i'?4:1,expected=count*stride;
     if(expected>MAX_FILE||p+length>buffer.length||encoding>1)throw Error('FBX array');
     const raw=encoding?zlib.inflateSync(buffer.subarray(p,p+length),{maxOutputLength:expected}):buffer.subarray(p,p+length);p+=length;
     if(raw.length!==expected)throw Error('FBX array size');
     if(tag==='i'){value=new Int32Array(count);for(let n=0;n<count;n++)value[n]=raw.readInt32LE(n*4);}
     else if(tag==='d'||tag==='f'){value=new Float64Array(count);for(let n=0;n<count;n++)value[n]=tag==='d'?raw.readDoubleLE(n*8):raw.readFloatLE(n*4);}
     else value=null;
   }else throw Error('Unsupported FBX property '+tag);
   state.p=p;return value;
 }
 function nodes(start,end,depth=0){
   if(depth>32)throw Error('FBX nesting');const result=[];
   for(let p=start;p+header<=end;){
     const next=numberAt(p),count=numberAt(p+(wide?8:4)),size=numberAt(p+(wide?16:8)),nameLen=buffer[p+header-1];
     if(next===0)break;if(next<=p||next>end||count>100000)throw Error('FBX node');
     const name=buffer.toString('utf8',p+header,p+header+nameLen),startProps=p+header+nameLen,childrenStart=startProps+size;
     if(childrenStart>next)throw Error('FBX node properties');
     if(wanted.has(name)){
       const state={p:startProps},props=[];for(let i=0;i<count;i++)props.push(property(state));
       if(state.p!==childrenStart)throw Error('FBX property size');
       result.push({name,props,children:nodes(childrenStart,next,depth+1)});
     }
     p=next;
   }
   return result;
 }
 const root=nodes(27,buffer.length),objects=root.find(n=>n.name==='Objects'),connections=root.find(n=>n.name==='Connections');
 if(!objects)throw Error('FBX has no objects');
 const models=new Map(objects.children.filter(n=>n.name==='Model').map(n=>[String(n.props[0]),String(n.props[1]).split('\u0000')[0].replace(/^Model::/,'')]));
 const names=new Map();for(const n of connections?.children||[])if(n.name==='C'&&n.props[0]==='OO'&&models.has(String(n.props[2])))names.set(String(n.props[1]),models.get(String(n.props[2])));
 const child=(n,key)=>n?.children.find(x=>x.name===key),val=(n,key)=>child(n,key)?.props[0];
 return objects.children.filter(n=>n.name==='Geometry'&&n.props[2]==='Mesh').map(n=>{
   const uv=child(n,'LayerElementUV');
   return {name:names.get(String(n.props[0]))||String(n.props[1]).split('\u0000')[0].replace(/^Geometry::/,''),vertices:val(n,'Vertices'),polygons:val(n,'PolygonVertexIndex'),uv:val(uv,'UV'),uvIndex:val(uv,'UVIndex'),mapping:val(uv,'MappingInformationType'),reference:val(uv,'ReferenceInformationType')};
 });
}

function asciiBlock(source,start){let depth=1;for(let i=start;i<source.length;i++){if(source[i]==='{')depth++;else if(source[i]==='}'&&--depth===0)return source.slice(start,i);}throw Error('FBX block');}
function asciiArray(source,key){const m=new RegExp('(?:^|\\n)\\s*'+key+':\\s*\\*([0-9]+)\\s*\\{\\s*a:\\s*([^}]+)\\}','m').exec(source||'');if(!m)return null;const length=Number(m[1]);if(length>4000000)throw Error('FBX array too large');const numbers=m[2].split(',').map(x=>Number(x.trim()));if(numbers.length!==length||numbers.some(x=>!Number.isFinite(x)))throw Error('FBX invalid array');return numbers;}
function asciiFbx(text){
 const models=new Map(Array.from(text.matchAll(/\bModel:\s*(-?\d+),\s*"Model::([^"]*)"/g),m=>[m[1],m[2]])),names=new Map();
 for(const m of text.matchAll(/\bC:\s*"OO",\s*(-?\d+)\s*,\s*(-?\d+)/g))if(models.has(m[2]))names.set(m[1],models.get(m[2]));
 return Array.from(text.matchAll(/\bGeometry:\s*(-?\d+),\s*"Geometry::([^"]*)",\s*"Mesh"\s*\{/g),m=>{
   const body=asciiBlock(text,m.index+m[0].length),uvMatch=/\bLayerElementUV:\s*\d+\s*\{/.exec(body),uv=uvMatch?asciiBlock(body,uvMatch.index+uvMatch[0].length):'';
   return {name:names.get(m[1])||m[2],vertices:asciiArray(body,'Vertices'),polygons:asciiArray(body,'PolygonVertexIndex'),uv:asciiArray(uv,'UV'),uvIndex:asciiArray(uv,'UVIndex'),mapping:/MappingInformationType:\s*"([^"]+)"/.exec(uv)?.[1],reference:/ReferenceInformationType:\s*"([^"]+)"/.exec(uv)?.[1]};
 });
}

function textMesh(text){
 const vertices=/# Vertex Count:\s*\r?\n(\d+)/.exec(text),start=text.indexOf('# Vertex Buffer:'),end=text.indexOf('# Number of Faces:');
 if(!vertices||start<0||end<0)throw Error('Unsupported text mesh');
 const count=Number(vertices[1]),lines=text.slice(start,end).split(/\r?\n/).slice(1).filter(x=>x.trim()&&!x.startsWith('#'));
 const stride=lines.length/count;if(!Number.isInteger(stride)||stride<3||count>250000)throw Error('Text mesh stride');
 const positions=[],uv=[];for(let i=0;i<count;i++){positions.push(...lines[i*stride].split(',').map(Number));uv.push(...lines[i*stride+2].split(',').map(Number));}
 const polygons=[];for(const m of text.slice(end).matchAll(/^\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*$/gm))polygons.push(Number(m[1]),Number(m[2]),-Number(m[3])-1);
 return [{name:'',vertices:positions,polygons,uv,mapping:'ByVertice',reference:'Direct',textUV:true}];
}

function loadMeshes(file){
 if(meshCache.has(file)){const value=meshCache.get(file);meshCache.delete(file);meshCache.set(file,value);return value;}
 const raw=readBounded(file),meshes=file.toLowerCase().endsWith('.txt')?textMesh(raw.toString('utf8')):raw.toString('ascii',0,18)==='Kaydara FBX Binary'?binaryFbx(raw):asciiFbx(raw.toString('utf8'));
 const usable=meshes.filter(m=>m.vertices?.length>=9&&m.polygons?.length>=3&&m.vertices.length<=750000&&m.polygons.length<=1000000);
 if(!usable.length)throw Error('No vehicle mesh');meshCache.set(file,usable);while(meshCache.size>3)meshCache.delete(meshCache.keys().next().value);return usable;
}

function pngTexture(file){
 const raw=readBounded(file);if(raw.readUInt32BE(0)!==0x89504e47)throw Error('Texture is not PNG');
 const width=raw.readUInt32BE(16),height=raw.readUInt32BE(20),bits=raw[24],kind=raw[25],channels={0:1,2:3,3:1,4:2,6:4}[kind];
 if(bits!==8||!channels||raw[28]!==0||width<1||height<1||width*height>16777216)throw Error('Unsupported PNG texture');
 let palette=null,transparency=null;const chunks=[];
 for(let p=8;p+12<=raw.length;){const length=raw.readUInt32BE(p),type=raw.toString('ascii',p+4,p+8);if(p+length+12>raw.length)throw Error('PNG chunk');const data=raw.subarray(p+8,p+8+length);if(type==='PLTE')palette=data;else if(type==='tRNS')transparency=data;else if(type==='IDAT')chunks.push(data);else if(type==='IEND')break;p+=length+12;}
 const rowBytes=width*channels,expected=(rowBytes+1)*height,packed=zlib.inflateSync(Buffer.concat(chunks),{maxOutputLength:expected});if(packed.length!==expected)throw Error('PNG scanlines');
 const pixels=Buffer.alloc(rowBytes*height);
 function paeth(a,b,c){const p=a+b-c,pa=Math.abs(p-a),pb=Math.abs(p-b),pc=Math.abs(p-c);return pa<=pb&&pa<=pc?a:pb<=pc?b:c;}
 for(let y=0;y<height;y++){
   const filter=packed[y*(rowBytes+1)];if(filter>4)throw Error('PNG filter');
   for(let x=0;x<rowBytes;x++){const dest=y*rowBytes+x,rawByte=packed[y*(rowBytes+1)+1+x],a=x>=channels?pixels[dest-channels]:0,b=y?pixels[dest-rowBytes]:0,c=y&&x>=channels?pixels[dest-rowBytes-channels]:0;pixels[dest]=(rawByte+(filter===1?a:filter===2?b:filter===3?(a+b)>>1:filter===4?paeth(a,b,c):0))&255;}
 }
 return {width,height,pixels,channels,kind,palette,transparency};
}

const crcTable=Array.from({length:256},(_,n)=>{let c=n;for(let k=0;k<8;k++)c=c&1?0xedb88320^(c>>>1):c>>>1;return c>>>0;});
function chunk(name,data){const header=Buffer.alloc(8);header.writeUInt32BE(data.length);header.write(name,4,'ascii');let crc=0xffffffff;for(const value of header.subarray(4))crc=crcTable[(crc^value)&255]^(crc>>>8);for(const value of data)crc=crcTable[(crc^value)&255]^(crc>>>8);const tail=Buffer.alloc(4);tail.writeUInt32BE((crc^0xffffffff)>>>0);return Buffer.concat([header,data,tail]);}
function png(pixels){const head=Buffer.alloc(13);head.writeUInt32BE(WIDTH);head.writeUInt32BE(HEIGHT,4);head[8]=8;head[9]=6;const rows=Buffer.alloc((WIDTH*4+1)*HEIGHT);for(let y=0;y<HEIGHT;y++)pixels.copy(rows,y*(WIDTH*4+1)+1,y*WIDTH*4,(y+1)*WIDTH*4);return Buffer.concat([Buffer.from([137,80,78,71,13,10,26,10]),chunk('IHDR',head),chunk('IDAT',zlib.deflateSync(rows,{level:3})),chunk('IEND',Buffer.alloc(0))]);}

function renderVehicle(descriptor){
 const all=loadMeshes(descriptor.meshFile);let mesh=descriptor.meshPart?all.find(m=>m.name.toLowerCase()===descriptor.meshPart.toLowerCase()):all.reduce((a,b)=>a.vertices.length>=b.vertices.length?a:b);
 if(!mesh||!mesh.uv)throw Error('Requested vehicle mesh or UV missing');
 let texture=pngTexture(descriptor.textureFile),projected;const vertices=mesh.vertices,mins=[Infinity,Infinity,Infinity],maxs=[-Infinity,-Infinity,-Infinity];
 for(let i=0;i<vertices.length;i++){const value=vertices[i];if(!Number.isFinite(value))throw Error('Invalid vehicle vertex');const a=i%3;mins[a]=Math.min(mins[a],value);maxs[a]=Math.max(maxs[a],value);}
 const axes=[0,1,2].sort((a,b)=>(maxs[a]-mins[a])-(maxs[b]-mins[b])),vertical=axes[0],long=axes[2],side=axes[1];
 const surfaces=[{mesh,texture,vertices}];
 for(const part of descriptor.parts||[]){
   try{const component=all.find(m=>m.name.toLowerCase()===part.meshPart.toLowerCase());if(component?.uv)surfaces.push({mesh:component,texture:part.textureFile===descriptor.textureFile?texture:pngTexture(part.textureFile),vertices:component.vertices});}catch{/* Optional component unavailable. */}
 }
 if(descriptor.wheelFile&&descriptor.wheelTexture&&descriptor.wheels?.length){
   try{
     const wheels=loadMeshes(descriptor.wheelFile),wheel=descriptor.wheelPart?wheels.find(m=>m.name.toLowerCase()===descriptor.wheelPart.toLowerCase()):wheels[0];if(!wheel)throw Error('Wheel mesh unavailable');
     const wheelTexture=pngTexture(descriptor.wheelTexture),wmin=[Infinity,Infinity,Infinity],wmax=[-Infinity,-Infinity,-Infinity];
     for(let i=0;i<wheel.vertices.length;i++){const a=i%3;wmin[a]=Math.min(wmin[a],wheel.vertices[i]);wmax[a]=Math.max(wmax[a],wheel.vertices[i]);}
     const waxes=[0,1,2].sort((a,b)=>(wmax[a]-wmin[a])-(wmax[b]-wmin[b]));
     const scale=descriptor.modelScale||1,bodyWidth=(maxs[side]-mins[side])*scale;
     for(const spec of descriptor.wheels.slice(0,12)){
       if(spec.width>bodyWidth||Math.abs(spec.offset[0])>bodyWidth||Math.abs(spec.offset[2])>(maxs[long]-mins[long])*scale)continue;
       const points=[];
       for(let i=0;i<wheel.vertices.length;i+=3){
         const position=[0,0,0];
         for(const [cursor,dest,center,size] of [[waxes[0],side,spec.offset[0],spec.width],[waxes[1],vertical,spec.offset[1],2*spec.radius],[waxes[2],long,spec.offset[2],2*spec.radius]]){
           const fraction=(wheel.vertices[i+cursor]-(wmax[cursor]+wmin[cursor])/2)/(wmax[cursor]-wmin[cursor]||1);
           position[dest]=(center+fraction*size)/scale;
         }
         points.push(...position);
       }
       surfaces.push({mesh:wheel,texture:wheelTexture,vertices:points});
     }
   }catch{/* Body preview remains available when a wheel model cannot be read. */}
 }
 let minX=Infinity,maxX=-Infinity,minY=Infinity,maxY=-Infinity;
 for(const surface of surfaces){surface.projected=[];const positions=surface.vertices;for(let i=0;i<positions.length;i+=3){const x=positions[i+side],y=positions[i+vertical],z=positions[i+long],horizontal=x*.574-z*.819,depth=x*.819+z*.574;const py=-y*.906+depth*.423;surface.projected.push([horizontal,py,y*.423+depth*.906,x,y,z]);minX=Math.min(minX,horizontal);maxX=Math.max(maxX,horizontal);minY=Math.min(minY,py);maxY=Math.max(maxY,py);}}
 const scale=Math.min((WIDTH-14)/(maxX-minX||1),(HEIGHT-14)/(maxY-minY||1)),ox=(WIDTH-(maxX-minX)*scale)/2-minX*scale,oy=(HEIGHT-(maxY-minY)*scale)/2-minY*scale;
 for(const surface of surfaces)for(const v of surface.projected){v[0]=v[0]*scale+ox;v[1]=v[1]*scale+oy;}
 const pixels=Buffer.alloc(WIDTH*HEIGHT*4),zbuf=new Float64Array(WIDTH*HEIGHT);zbuf.fill(-Infinity);
 function uv(point,corner){const mapping=mesh.mapping||'ByPolygonVertex',i=mapping==='ByVertice'||mapping==='ByVertex'||mapping==='ByControlPoint'?point:corner;const n=mesh.reference==='IndexToDirect'||mesh.reference==='Index'?mesh.uvIndex?.[i]:i;if(n==null||!Number.isFinite(mesh.uv[n*2])||!Number.isFinite(mesh.uv[n*2+1]))return [0,0];return [mesh.uv[n*2],mesh.textUV?mesh.uv[n*2+1]:1-mesh.uv[n*2+1]];}
 function color(u,v,shade,index){
   const x=Math.min(texture.width-1,Math.max(0,Math.floor((u-Math.floor(u))*texture.width))),y=Math.min(texture.height-1,Math.max(0,Math.floor((v-Math.floor(v))*texture.height))),p=(y*texture.width+x)*texture.channels;let r,g,b;
   if(texture.kind===3){const n=texture.pixels[p]*3;r=texture.palette?.[n]||0;g=texture.palette?.[n+1]||0;b=texture.palette?.[n+2]||0;}
   else if(texture.channels<=2)r=g=b=texture.pixels[p];else{r=texture.pixels[p];g=texture.pixels[p+1];b=texture.pixels[p+2];}
   pixels[index]=Math.min(255,r*shade);pixels[index+1]=Math.min(255,g*shade);pixels[index+2]=Math.min(255,b*shade);pixels[index+3]=255;
 }
 function triangle(a,b,c){
   const p=projected[a.index],q=projected[b.index],r=projected[c.index];if(!p||!q||!r)return;
   const area=(q[0]-p[0])*(r[1]-p[1])-(q[1]-p[1])*(r[0]-p[0]);if(Math.abs(area)<.001)return;
   const ux=q[3]-p[3],uy=q[4]-p[4],uz=q[5]-p[5],vx=r[3]-p[3],vy=r[4]-p[4],vz=r[5]-p[5];const nx=uy*vz-uz*vy,ny=uz*vx-ux*vz,nz=ux*vy-uy*vx,normal=Math.hypot(nx,ny,nz)||1;
   const shade=.72+.28*Math.abs((nx*.35+ny*.85+nz*.35)/normal),ua=uv(a.index,a.corner),ub=uv(b.index,b.corner),uc=uv(c.index,c.corner);
   const left=Math.max(0,Math.floor(Math.min(p[0],q[0],r[0]))),right=Math.min(WIDTH-1,Math.ceil(Math.max(p[0],q[0],r[0]))),top=Math.max(0,Math.floor(Math.min(p[1],q[1],r[1]))),bottom=Math.min(HEIGHT-1,Math.ceil(Math.max(p[1],q[1],r[1])));
   for(let y=top;y<=bottom;y++)for(let x=left;x<=right;x++){
     const dx=x+.5-p[0],dy=y+.5-p[1],w1=(dx*(r[1]-p[1])-dy*(r[0]-p[0]))/area,w2=((q[0]-p[0])*dy-(q[1]-p[1])*dx)/area,w0=1-w1-w2;
     if(w0<0||w1<0||w2<0)continue;const depth=p[2]*w0+q[2]*w1+r[2]*w2,i=y*WIDTH+x;if(depth<=zbuf[i])continue;zbuf[i]=depth;color(ua[0]*w0+ub[0]*w1+uc[0]*w2,ua[1]*w0+ub[1]*w1+uc[1]*w2,shade,i*4);
   }
 }
 for(const surface of surfaces){mesh=surface.mesh;texture=surface.texture;projected=surface.projected;let polygon=[];for(let n=0;n<mesh.polygons.length;n++){const value=mesh.polygons[n];polygon.push({index:value<0?-value-1:value,corner:n});if(value<0){for(let i=1;i<polygon.length-1;i++)triangle(polygon[0],polygon[i],polygon[i+1]);polygon=[];}}}
 if(!pixels.some((v,i)=>i%4===3&&v))throw Error('Empty vehicle preview');return png(pixels);
}

if(parentPort)parentPort.on('message',({id,descriptor})=>{try{parentPort.postMessage({id,png:renderVehicle(descriptor)});}catch(error){parentPort.postMessage({id,error:error.message});}});
module.exports={renderVehicle};


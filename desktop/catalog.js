const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const {parentPort,workerData} = require('node:worker_threads');
const read = p => {try{if(fs.statSync(p).size>16*1024*1024)return '';return fs.readFileSync(p,'utf8').replace(/^\uFEFF/,'')}catch{return ''}};
const dirs = p => {try{return fs.readdirSync(p,{withFileTypes:true}).filter(x=>x.isDirectory()).map(x=>path.join(p,x.name))}catch{return []}};
function files(root, extension, depth=0) {
  const result=[];
  if(depth>32)return result;
  try {
    for(const entry of fs.readdirSync(root,{withFileTypes:true})) {
      const file=path.join(root,entry.name);
      if(entry.isDirectory()) result.push(...files(file,extension,depth+1));
      if(entry.isFile() && entry.name.toLowerCase().endsWith(extension)) result.push(file);
    }
  } catch {}
  return result;
}
function discover(extra) {
  const steam=path.join(process.env['ProgramFiles(x86)']||'C:\\Program Files (x86)','Steam');
  const libraries=[steam,...Array.from(read(path.join(steam,'steamapps','libraryfolders.vdf')).matchAll(/"path"\s+"([^"]+)"/g),m=>m[1].replace(/\\\\/g,'\\'))];
  const game=libraries.map(p=>path.join(p,'steamapps','common','ProjectZomboid')).find(p=>fs.existsSync(path.join(p,'media','scripts')));
  const roots=[...libraries.map(p=>path.join(p,'steamapps','workshop','content','108600')),path.join(os.homedir(),'Zomboid','mods'),path.join(os.homedir(),'Zomboid','Workshop'),...(extra?[path.resolve(extra)]:[])];
  return {game,roots:[...new Set(roots)]};
}
function parseItems(source, translations, mod) {
  source=sourceClean(source); const tokens=source.matchAll(/\b(module|item)\s+([\w-]+)\s*\{|[{}]/g);
  let depth=0, module='', moduleDepth=0, current=null;
  const items=[];
  for(const match of tokens) {
    if(match[1]==='module'){module=match[2];moduleDepth=++depth;}
    else if(match[1]==='item'){
      depth++;
      if(module && !current && depth===moduleDepth+1)current={name:match[2],depth,start:match.index+match[0].length};
    } else if(match[0]==='{')depth++;
    else {
      if(current && depth===current.depth){
        const body=source.slice(current.start,match.index);
        const field=name=>new RegExp('(?:^|[\\n,])\\s*'+name+'\\s*=\\s*([^,\\r\\n}]+)','i').exec(body)?.[1].trim().replace(/^"|"$/g,'')||'';
        const id=module+'.'+current.name;
        items.push({id,name:translations[id]||field('DisplayName')||current.name,category:field('DisplayCategory')||field('ItemType')||field('Type')||'Sonstige',icon:field('Icon'),mod});
        current=null;
      }
      if(depth===moduleDepth){module='';moduleDepth=0;}
      depth--;
    }
  }
  return items;
}
function sourceClean(s){return s.replace(/\/\*[\s\S]*?\*\//g,'').replace(/\/\/[^\r\n]*/g,'')}
function vehicleDefinitions(source){
 const text=sourceClean(source),results=[];let depth=0,module='',moduleDepth=0,current=null;
 for(const m of text.matchAll(/\b(module|template\s+vehicle|vehicle|model)\s+([\w-]+)\s*\{|[{}]/g)){
   if(m[1]==='module'){module=m[2];moduleDepth=++depth;}
   else if(m[1]){depth++;if(module&&depth===moduleDepth+1)current={kind:m[1].replace(/\s+/g,' '),id:module+'.'+m[2],name:m[2],depth,start:m.index+m[0].length};}
   else if(m[0]==='{')depth++;
   else {if(current&&current.depth===depth){results.push({...current,body:text.slice(current.start,m.index)});current=null;}if(depth===moduleDepth){module='';moduleDepth=0;}depth--;}
 }
 return results;
}
function scriptValue(body,key){const m=new RegExp('(?:^|[\\n,])\\s*'+key+'\\s*=\\s*([^,\\r\\n}]+)','i').exec(body||'');return m?m[1].trim().replace(/^"|"$/g,''):'';}
function firstBlock(body,name){const m=new RegExp('(?:^|\\n)\\s*'+name+'(?:\\s+[\\w-]+)?\\s*\\{','i').exec(body||'');if(!m)return '';let depth=1,start=m.index+m[0].length;for(let i=start;i<body.length;i++){if(body[i]==='{')depth++;else if(body[i]==='}'&&--depth===0)return body.slice(start,i);}return '';}
function namedBlocks(body,type){const result=[];for(const m of body.matchAll(new RegExp('\\b'+type+'\\s+([\\w*-]+)\\s*\\{','g'))){let depth=1,start=m.index+m[0].length;for(let i=start;i<body.length;i++){if(body[i]==='{')depth++;else if(body[i]==='}'&&--depth===0){result.push({name:m[1],body:body.slice(start,i)});break;}}}return result;}
function translations(media,language) {
 const result={};
 for(const lang of language==='en'?['EN']:['EN','DE']){
   const base=path.join(media,'lua','shared','Translate',lang);
   try{Object.assign(result,JSON.parse(read(path.join(base,'ItemName.json'))))}catch{}
   for(const m of read(path.join(base,'ItemName_'+lang+'.txt')).matchAll(/\b(?:ItemName_)?([\w.-]+)\s*=\s*"([^"]*)"/g))result[m[1]]=m[2];
 }
 return result;
}
function scan(extra,version='42.99',language='de') {
 const {game,roots}=discover(extra);
 const items=new Map(), icons=new Map(), assets=[], mods=[], seen=new Set(), errors=[], vehicles=new Map(), regions=new Map(), vehicleAssets=new Map();
 const mainMedia=game?path.join(game,"media"):null;
 const vehicleOverlays=new Map(), vehicleTemplates=new Map(), modelDefs=new Map(), vehicleMedia=new Map(), vehicleNames=new Map();
 const versionParts=v=>v.split('.').map(Number);
 function compare(a,b){const x=versionParts(a),y=versionParts(b);for(let n=0;n<Math.max(x.length,y.length);n++){const diff=(x[n]||0)-(y[n]||0);if(diff)return diff}return 0}
 function uiTranslations(media) {
   const result={};
   for(const lang of language==='en'?['EN']:['EN','DE']){
     try{Object.assign(result,JSON.parse(read(path.join(media,'lua','shared','Translate',lang,'IG_UI.json'))))}catch{}
     for(const m of read(path.join(media,'lua','shared','Translate',lang,'IG_UI_'+lang+'.txt')).matchAll(/\b(IGUI_VehicleName[\w.-]+)\s*=\s*"([^"]*)"/g))result[m[1]]=m[2];
   }
   return result;
 }
 const qualified=(id,context)=>id.includes('.')?id:context.split('.')[0]+'.'+id;
 const lookup=(map,mod,id)=>map.get(mod+'\u0000'+id)||map.get('Grundspiel\u0000'+id);
 function resolveVehicle(def,seen=new Set()){
   if(!def||seen.size>24||seen.has(def))return {model:'',skin:'',wheels:{},parts:{}};seen.add(def);
   let result={model:'',skin:'',wheels:{},parts:{}};
   for(const m of def.body.matchAll(/(?:^|[\n,])\s*template!?\s*=\s*([^,\r\n}]+)/g)){
     const name=m[1].trim().split('/')[0],parent=lookup(vehicleTemplates,def.mod,qualified(name,def.id));
     const inherited=resolveVehicle(parent,seen);if(inherited.model)result.model=inherited.model;if(inherited.skin)result.skin=inherited.skin;Object.assign(result.wheels,inherited.wheels);Object.assign(result.parts,inherited.parts);
   }
   result.model=scriptValue(firstBlock(def.body,'model'),'file')||result.model;
   result.skin=scriptValue(firstBlock(def.body,'skin'),'texture')||result.skin;
   for(const m of def.body.matchAll(/\bwheel\s+([\w-]+)\s*\{([^{}]*)\}/g)){
     const offset=scriptValue(m[2],'offset').split(/\s+/).map(v=>Number(v.replace(/f$/i,''))),radius=Number(scriptValue(m[2],'radius').replace(/f$/i,'')),width=Number(scriptValue(m[2],'width').replace(/f$/i,''));
     if(offset.length===3&&offset.every(Number.isFinite)&&radius>0&&width>0)result.wheels[m[1]]={offset,radius,width};
   }
   for(const part of namedBlocks(def.body,'part'))if(/^(?:Door(?:Front|Rear)|EngineDoor|TrunkDoor|Windshield|Window(?:Front|Rear)|GloveBox|TireFrontLeft)/i.test(part.name)){
     const models=namedBlocks(part.body,'model'),selected=part.name==='GloveBox'?models.slice(0,4):models.slice(0,1);
     for(const m of selected){const file=scriptValue(m.body,'file'),offset=scriptValue(m.body,'offset'),rotate=scriptValue(m.body,'rotate');if(file&&(!offset||offset.split(/\s+/).every(v=>Number(v)===0))&&(!rotate||rotate.split(/\s+/).every(v=>Number(v)===0)))result.parts[part.name+'/'+m.name]=qualified(file,def.id);}
   }
   return result;
 }
 function mediaResource(mod,folder,name,ext){
   if(!name||!/^[a-zA-Z0-9_ .\-/]+$/.test(name)||name.startsWith('/')||name.split('/').includes('..'))return null;
   const roots=[...(vehicleMedia.get(mod)||[])].reverse();if(mod!=='Grundspiel'&&mainMedia)roots.push(mainMedia);
   for(const root of roots){const file=path.join(root,folder,name.endsWith(ext)?name:name+ext);if(fs.existsSync(file)&&fs.statSync(file).isFile())return file;}
   if(mod!=='Grundspiel'){
     const matches=new Set();for(const [other,roots] of vehicleMedia)if(other!==mod&&other!=='Grundspiel')for(const root of roots){const file=path.join(root,folder,name.endsWith(ext)?name:name+ext);if(fs.existsSync(file)&&fs.statSync(file).isFile())matches.add(file);}
     if(matches.size===1)return [...matches][0];
   }
   return null;
 }
 function vehiclePicture(def,appearance){
   const modelName=qualified(appearance.model,def.id),model=lookup(modelDefs,def.mod,modelName);
   const mesh=model?scriptValue(model.body,'mesh'):'';const [meshName,meshPart='']=mesh.split('|');
   const texture=mediaResource(def.mod,'textures',appearance.skin||scriptValue(model?.body,'texture'),'.png');
   const meshFile=mediaResource(model?.mod||def.mod,'models_X',meshName,'.fbx')||mediaResource(model?.mod||def.mod,'models',path.basename(meshName||''),'.txt');
   const prefix=vehicleOverlays.get(def.mod+'\u0000'+def.id)||vehicleOverlays.get('Grundspiel\u0000'+def.id);
   const overlay=prefix&&/^[a-zA-Z0-9_]+$/.test(prefix)?mediaResource(def.mod,path.join('ui','vehicles','mechanic overlay'),prefix+'base','.png'):null;
   const specificOverlay=def.mod!=='Grundspiel'&&overlay&&vehicleOverlays.has(def.mod+'\u0000'+def.id);
   const fallback=overlay||texture;
   const modelScale=Number(scriptValue(model?.body,'scale'))||1;
   const wheelModel=lookup(modelDefs,def.mod,Object.entries(appearance.parts).find(([name])=>name.startsWith('TireFrontLeft/'))?.[1]||'');
   const [wheelMesh,wheelPart='']=scriptValue(wheelModel?.body,'mesh').split('|');
   const actualWheel=wheelModel&&wheelMesh?mediaResource(wheelModel.mod,'models_X',wheelMesh,'.fbx'):null;
   const wheelFile=actualWheel||mediaResource('Grundspiel','models','Vehicles_Wheel','.txt');
   const wheelTexture=actualWheel?mediaResource(wheelModel.mod,'textures',scriptValue(wheelModel.body,'texture'),'.png'):mediaResource('Grundspiel','textures','Vehicles/vehicle_wheel','.png');
   const parts=[];
   if(meshPart&&meshFile)for(const modelId of Object.values(appearance.parts)){
     const part=lookup(modelDefs,def.mod,modelId);if(!part)continue;
     const [partMesh,partName='']=scriptValue(part.body,'mesh').split('|');
     if(partName&&partName!==meshPart&&partMesh.toLowerCase()===meshName.toLowerCase()&&!parts.some(p=>p.meshPart===partName)){
       parts.push({meshPart:partName,textureFile:mediaResource(part.mod,'textures',scriptValue(part.body,'texture'),'.png')||texture});
     }
   }
   const preview=meshFile&&texture&&!(meshPart&&specificOverlay&&parts.length<2)?{meshFile,meshPart,textureFile:texture,parts:parts.slice(0,20),modelScale,wheels:wheelFile&&wheelTexture?Object.values(appearance.wheels):[],wheelFile,wheelTexture,wheelPart:actualWheel?wheelPart:''}:null;
   if(!preview&&!fallback)return null;
   const key=preview?JSON.stringify(preview):fallback;
   if(!vehicleAssets.has(key))vehicleAssets.set(key,assets.push(preview?{preview,file:fallback}:{file:fallback})-1);
   return {asset:vehicleAssets.get(key),kind:preview?'model':overlay?'diagram':'skin'};
 }
 function getRegions(media,mod) {
   for(const folder of dirs(path.join(media,'maps'))){
     const source=read(path.join(folder,'spawnpoints.lua'));
     for(const m of source.matchAll(/\{([^{}]*\bposX\s*=\s*-?\d+[^{}]*)\}/g)){
       const number=key=>{const match=new RegExp('\\b'+key+'\\s*=\\s*(-?\\d+)').exec(m[1]);return match?Number(match[1]):null};
       let x=number('posX'),y=number('posY'),z=number('posZ')??0;
       if(x==null||y==null||z!==0)continue;
       const wx=number('worldX'),wy=number('worldY');
       if(wx!==null&&wy!==null){x+=wx*300;y+=wy*300;}
       if(!Number.isInteger(x)||!Number.isInteger(y)||Math.abs(x)>1000000||Math.abs(y)>1000000)continue;
       const name=path.basename(folder);
       regions.set(mod+'\u0000'+name,{name,mod,x,y,z});
       break;
     }
   }
 }
 function addMedia(media,mod,iconMap) {
   const ui=uiTranslations(media);
   if(!vehicleMedia.has(mod))vehicleMedia.set(mod,[]);vehicleMedia.get(mod).push(media);
   vehicleNames.set(mod,{...(vehicleNames.get(mod)||{}),...ui});
   for(const file of files(path.join(media,'lua','client'),'.lua').filter(f=>/mech.*overlay/i.test(path.basename(f)))){
     const overlays=read(file);
     for(const m of overlays.matchAll(/CarList\s*\[\s*["']([^"']+)["']\s*\]\s*=\s*\{[^}]*?imgPrefix\s*=\s*["']([^"']+)["']/g))vehicleOverlays.set(mod+'\u0000'+m[1],m[2]);
     for(const m of overlays.matchAll(/\[\s*["']([\w.-]+\.[\w.-]+)["']\s*\]\s*=\s*["']([\w-]+_)["']/g))vehicleOverlays.set(mod+'\u0000'+m[1],m[2]);
     for(const m of overlays.matchAll(/CarList\s*\[\s*["']([^"']+)["']\s*\]\s*=\s*(?:ISCarMechanicsOverlay\.)?CarList\s*\[\s*["']([^"']+)["']\s*\]/g)){const prefix=vehicleOverlays.get(mod+'\u0000'+m[2]);if(prefix)vehicleOverlays.set(mod+'\u0000'+m[1],prefix);}
   }
   getRegions(media,mod);
   const translated=translations(media,language);
   for(const file of files(path.join(media,'scripts'),'.txt')){
      const raw=read(file);
      if(/\b(?:vehicle|model)\s+[\w-]+\s*\{/.test(raw))for(const def of vehicleDefinitions(raw)){
        const key=mod+'\u0000'+def.id,entry={...def,mod};
        if(def.kind==='vehicle')vehicles.set(key,entry);
        else if(def.kind==='template vehicle')vehicleTemplates.set(key,entry);
        else if(def.kind==='model')modelDefs.set(key,entry);
      }
      if(!/\bitem\s+[\w-]+\s*\{/.test(raw))continue;
      for(const item of parseItems(raw,translated,mod))items.set(mod+"\u0000"+item.id,item);
   }
   for(const file of files(path.join(media,'textures'),'.png')){
     const name=path.basename(file,'.png');
     if(!name.startsWith('Item_'))continue;
     const id=assets.push({file})-1;iconMap.set(name,{asset:id});
   }
   for(const file of files(path.join(media,'texturepacks'),'.pack')){
     if(mod==='Grundspiel' && !/^UI\d*\.pack$/i.test(path.basename(file)))continue;
     try {
       if(fs.statSync(file).size>128*1024*1024)throw Error('texture pack exceeds size limit');
       const b=fs.readFileSync(file);
       if(b.toString('ascii',0,4)!=='PZPK')continue;
       let p=8;
       const int=()=>{const v=b.readInt32LE(p);p+=4;return v};
       const str=()=>{const n=int();if(n<0||n>4096)throw Error('name');const v=b.toString('utf8',p,p+n);p+=n;return v};
       const pages=int();
       if(pages<0||pages>10000)continue;
       for(let n=0;n<pages;n++){
         str();const count=int();int();const records=[];
         if(count<0||count>100000)throw Error('count');
         for(let j=0;j<count;j++){const name=str(),x=int(),y=int(),w=int(),h=int();p+=16;if(name.startsWith('Item_'))records.push({name,x,y,w,h})}
         const length=int(),offset=p;
         if(length<24||length>32*1024*1024||p+length>b.length||b.readUInt32BE(p)!==0x89504e47)throw Error('png');
         const width=b.readUInt32BE(p+16),height=b.readUInt32BE(p+20);
         if(width<1||height<1||width*height>16777216)throw Error('texture dimensions');
         if(records.length){const asset=assets.push({file,offset,length})-1;for(const r of records)if(r.x>=0&&r.y>=0&&r.w>0&&r.h>0&&r.x+r.w<=width&&r.y+r.h<=height)iconMap.set(r.name,{asset,x:r.x,y:r.y,w:r.w,h:r.h,width,height})}
         p+=length;
       }
     } catch(e){errors.push(path.basename(file)+': '+e.message)}
   }
 }
 function visit(root,depth=0){
   if(depth>6||seen.has(root))return;seen.add(root);
   const versions=dirs(root).filter(p=>/^42(?:\.\d+)*$/.test(path.basename(p))&&compare(path.basename(p),version)<=0).sort((a,b)=>compare(path.basename(b),path.basename(a)));
   const selected=versions.find(p=>fs.existsSync(path.join(p,'mod.info')));
   const info=read(path.join(selected||root,'mod.info'));
   if(info){
     const id=/^id\s*=\s*(.+)$/mi.exec(info)?.[1].trim()||path.basename(root);
     mods.push(id);
     const own=new Map();
     icons.set(id,own);
     if(selected){addMedia(path.join(root,'common','media'),id,own);addMedia(path.join(selected,'media'),id,own)}
     else addMedia(path.join(root,'media'),id,own);
     return;
   }
   if(fs.existsSync(path.join(root,'scripts'))){const own=new Map();const id=path.basename(path.dirname(root));icons.set(id,own);mods.push(id);addMedia(root,id,own);return}
   for(const child of dirs(root))if(!['media','common'].includes(path.basename(child)))visit(child,depth+1);
 }
 const base=new Map();icons.set('Grundspiel',base);
 if(game)addMedia(path.join(game,'media'),'Grundspiel',base);
 for(const root of roots)visit(root);
 const result=[...items.values()].map(item=>{
   const name=item.icon.startsWith('Item_')?item.icon:'Item_'+item.icon;
   return {...item,image:icons.get(item.mod)?.get(name)||base.get(name)||null};
 }).sort((a,b)=>a.name.localeCompare(b.name,'de'));
  const translated=mainMedia?uiTranslations(mainMedia):{};
 const skillIds=['Cooking','Fitness','Strength','Blunt','Axe','Lightfoot','Nimble','Sprinting','Sneak','Woodwork','Aiming','Reloading','Farming','Fishing','Trapping','PlantScavenging','Doctor','Electricity','Blacksmith','MetalWelding','Melting','Mechanics','Spear','Maintenance','SmallBlade','LongBlade','SmallBlunt','Tailoring','Tracking','Husbandry','FlintKnapping','Masonry','Pottery','Carving','Butchering','Glassmaking'];
 const aliases={Woodwork:'Carpentry',PlantScavenging:'Foraging',Lightfoot:'Lightfooted',Sneak:'Sneaking'};
 const skills=skillIds.map(id=>({id,name:translated['IGUI_perks_'+(aliases[id]||id)]||id})).sort((a,b)=>a.name.localeCompare(b.name,language));
 const vehicleList=[...vehicles.values()].map(v=>{
   const appearance=resolveVehicle(v),name=(vehicleNames.get(v.mod)||{})['IGUI_VehicleName'+v.name]||v.name;
   return {id:v.id,name,mod:v.mod,model:appearance.model,skin:appearance.skin,image:vehiclePicture(v,appearance)};
 }).sort((a,b)=>a.name.localeCompare(b.name,language));
 const regionList=[...regions.values()].sort((a,b)=>a.name.localeCompare(b.name,language));
 return {items:result,assets,mods:[...new Set(mods)],game,errors,skills,vehicles:vehicleList,regions:regionList};
}
function gameInfo() {
 const {game}=discover();
 if(!game)return {buildId:'',version:''};
 const manifest=read(path.join(path.dirname(path.dirname(game)),'appmanifest_108600.acf'));
 const buildId=/"buildid"\s+"([^"]+)"/i.exec(manifest)?.[1]||'';
 const version=read(path.join(os.homedir(),'Zomboid','version.txt')).split(/\r?\n/)[0]?.split(' ')[0]||'';
 return {buildId,version,game};
}
if(parentPort)parentPort.postMessage(scan(workerData.extra,workerData.version,workerData.language));
module.exports={scan,parseItems,vehicleDefinitions,gameInfo};






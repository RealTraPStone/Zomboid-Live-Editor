const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const {parentPort,workerData} = require('node:worker_threads');
const read = p => {try{return fs.readFileSync(p,'utf8').replace(/^\uFEFF/,'')}catch{return ''}};
const dirs = p => {try{return fs.readdirSync(p,{withFileTypes:true}).filter(x=>x.isDirectory()).map(x=>path.join(p,x.name))}catch{return []}};
function files(root, extension) {
  const result=[];
  try {
    for(const entry of fs.readdirSync(root,{withFileTypes:true})) {
      const file=path.join(root,entry.name);
      if(entry.isDirectory()) result.push(...files(file,extension));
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
 const items=new Map(), icons=new Map(), assets=[], mods=[], seen=new Set(), errors=[];
 const versionParts=v=>v.split('.').map(Number);
 function compare(a,b){const x=versionParts(a),y=versionParts(b);for(let n=0;n<Math.max(x.length,y.length);n++){const diff=(x[n]||0)-(y[n]||0);if(diff)return diff}return 0}
 function addMedia(media,mod,iconMap) {
   const translated=translations(media,language);
   for(const file of files(path.join(media,'scripts'),'.txt')){
      const raw=read(file);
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
         if(length<24||p+length>b.length||b.readUInt32BE(p)!==0x89504e47)throw Error('png');
         const width=b.readUInt32BE(p+16),height=b.readUInt32BE(p+20);
         if(records.length){const asset=assets.push({file,offset,length})-1;for(const r of records)iconMap.set(r.name,{asset,x:r.x,y:r.y,w:r.w,h:r.h,width,height})}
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
 return {items:result,assets,mods:[...new Set(mods)],game,errors};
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
module.exports={scan,parseItems,gameInfo};





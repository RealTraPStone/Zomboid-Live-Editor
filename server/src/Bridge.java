package zle;
import java.lang.reflect.*;
import java.nio.charset.StandardCharsets;
import java.util.*;
import java.sql.*;
import java.nio.*;
import java.nio.file.*;
import java.io.*;
import java.security.MessageDigest;
import java.util.concurrent.atomic.AtomicLong;
import java.util.concurrent.ConcurrentHashMap;

public final class Bridge {
    private static final AtomicLong last=new AtomicLong();
    private static final String SERVER="zombie.network.GameServer";
    private static final Set<Object> capturedPlayers=Collections.newSetFromMap(new WeakHashMap<>());
    private static final Set<Path> capturedDeaths=new LinkedHashSet<>();
    private static final int DEATH_MAGIC=0x5a4c4432, MAX_CHARACTER=1048576;
    private static final int DEFAULT_REVIVE_RADIUS=100,MAX_REVIVE_RADIUS=300;
    private static final long CLEAR_INTERVAL=250_000_000L, WAIT_INTERVAL=1_000_000_000L, LOGIN_CLEAR_TIME=10_000_000_000L, MAX_CLEAR_TIME=40_000_000_000L;
    private static final int CLEAR_BATCH=100;
    private static final Map<Integer,RevivalZone> revivalZones=new ConcurrentHashMap<>();
    private static volatile boolean revivalZonesLoaded;
    private static long nextRevivalCheck,nextRevivalLoad,lastRevivalError;
    private static final ClassValue<Boolean> humanPlayers=new ClassValue<Boolean>(){
        protected Boolean computeValue(Class<?> candidate){
            for(Class<?> c=candidate;c!=null;c=c.getSuperclass()){
                if(c.getName().equals("zombie.characters.animals.IsoAnimal"))return false;
                if(c.getName().equals("zombie.characters.IsoPlayer"))return true;
            }
            return false;
        }
    };
    private static Class<?> type(String name)throws Exception{return Class.forName(name);}
    private static Object field(String className,String name)throws Exception{return type(className).getField(name).get(null);}
    private static Class<?> boxed(Class<?> p){
        if(p==int.class)return Integer.class;if(p==short.class)return Short.class;if(p==long.class)return Long.class;
        if(p==float.class)return Float.class;if(p==double.class)return Double.class;if(p==boolean.class)return Boolean.class;
        if(p==byte.class)return Byte.class;if(p==char.class)return Character.class;return p;
    }
    private static Object invoke(Class<?> owner,Object target,String name,Object... args)throws Exception{
        for(Method m:owner.getMethods()){
            if(!m.getName().equals(name)||m.getParameterCount()!=args.length||Modifier.isStatic(m.getModifiers())!=(target==null))continue;
            Class<?>[] params=m.getParameterTypes();boolean match=true;
            for(int i=0;i<args.length;i++)if(args[i]==null?params[i].isPrimitive():!boxed(params[i]).isInstance(args[i])){match=false;break;}
            if(match)return m.invoke(target,args);
        }
        throw new NoSuchMethodException(owner.getName()+"."+name);
    }
    private static Object call(Object target,String name,Object... args)throws Exception{return invoke(target.getClass(),target,name,args);}
    private static Object stat(String owner,String name,Object... args)throws Exception{return invoke(type(owner),null,name,args);}
    private static List<?> list(Object value){return (List<?>)value;}
    private static int number(Object value){return ((Number)value).intValue();}
    private static String text(Object value){return String.valueOf(value).replaceAll("[\\p{Cntrl}]"," ");}
    private static String row(Object... values){StringJoiner out=new StringJoiner("\t");for(Object value:values)out.add(text(value));return out.toString();}
    private static String decode(String encoded){return encoded.equals("-")?"":new String(Base64.getUrlDecoder().decode(encoded),StandardCharsets.UTF_8);}
    private static String response(boolean ok,String value){return "ZLE1 "+(ok?"OK ":"ERR ")+Base64.getEncoder().encodeToString(value.getBytes(StandardCharsets.UTF_8));}
    public static String dispatch(String command){
        if(command==null||!command.startsWith("zle1 ")){
            try{return (String)stat(SERVER,"zleOriginalRcon",command);}catch(Throwable e){return "Server command failed: "+e.getClass().getSimpleName();}
        }
        try{
            if(command.length()>1200)return response(false,"Request too long");
            String[] parts=command.split(" ",-1);
            if(parts.length==2&&parts[1].equals("ping"))return response(true,"Zomboid Live Editor server bridge v0.21");
            if(parts.length!=5)return response(false,"Invalid request");
            long now=System.nanoTime(),previous=last.get();if((previous!=0&&now-previous<750_000_000L)||!last.compareAndSet(previous,now))return response(false,"Wait one second");
            String name=decode(parts[2]),key=decode(parts[3]),value=decode(parts[4]);
                        if(name.isEmpty()||name.length()>100||key.length()>120||value.length()>120)return response(false,"Invalid parameters");
            if(parts[1].equals("roster"))return response(true,offlineRoster(value));
            if(parts[1].equals("vehicles"))return response(true,vehicleRegistry(value));
            if(name.startsWith("@"))return response(true,offlineExecute(Integer.parseInt(name.substring(1)),parts[1],key,value));
            Object player=null;
            for(Object p:list(stat(SERVER,"getPlayers")))if(name.equals(call(p,"getUsername"))){player=p;break;}
            if(player==null||Boolean.TRUE.equals(call(player,"isDead")))return response(false,"Player offline or dead");
            String operation=parts[1];
            if(operation.equals("spawnVehicle"))return response(true,spawnVehicle(player,key));
            if(operation.equals("savePlayer")){queuePlayerSave(player);return response(true,"Player save queued");}
            boolean mutation=Set.of("add","addMany","remove","condition","level","trait","heal","healPart","maxSkills","allTraits","allTraitsPositive").contains(operation);
            if(mutation&&stat(SERVER,"getConnectionFromPlayer",player)==null)return response(false,"Player connection unavailable");
            String result=execute(player,operation,key,value,false);
            if(mutation){
                try{queuePlayerSave(player);}catch(Exception e){throw new IllegalStateException("Live change applied, but saving failed. Inspect the player before retrying.",e);}
                result+="; player save queued";
            }
            if(result.length()>45000)return response(false,"Response too large");
            return response(true,result);
        }catch(Throwable e){
            Throwable cause=e instanceof InvocationTargetException&&e.getCause()!=null?e.getCause():e;
            String message=cause.getMessage();
            System.err.println("[ZLE] "+cause.getClass().getSimpleName()+": "+message);
            return response(false,message==null?cause.getClass().getSimpleName():message);
        }
    }
    public static String dispatchChat(String command,Object connection){
        String line=command==null?"":command.trim();
        if(line.startsWith("/"))line=line.substring(1);
        String[] parts=line.split("\\s+",-1);
        if(!parts[0].equalsIgnoreCase("revive")){
            try{
                Method original=Class.forName(SERVER).getDeclaredMethod("zleOriginalServerCommand",String.class,Class.forName("zombie.core.raknet.UdpConnection"));
                original.setAccessible(true);
                return (String)original.invoke(null,command,connection);
            }catch(ReflectiveOperationException e){return "Server command failed: "+e.getClass().getSimpleName();}
        }
        try{
            if(connection!=null){
                Object role=call(connection,"getRole"),admin=stat("zombie.characters.Roles","getDefaultForAdmin");
                if(role==null||admin==null||role!=admin)return "Admin permission required.";
            }
            if(line.length()>200||parts.length<2||parts.length>3||parts[1].length()>100)
                return "Usage: /revive <username|@characterID> [radius 0-300]";
            int radius=parts.length==3?bounded(parts[2],0,MAX_REVIVE_RADIUS):DEFAULT_REVIVE_RADIUS;
            long now=System.nanoTime(),previous=last.get();
            if((previous!=0&&now-previous<750_000_000L)||!last.compareAndSet(previous,now))return "Wait one second.";
            Object db=database();
            String result;
            synchronized(db){
                int id;
                if(parts[1].startsWith("@"))id=Integer.parseInt(parts[1].substring(1));
                else{
                    try(PreparedStatement p=connection(db).prepareStatement("SELECT id FROM networkPlayers WHERE world=? AND username=? COLLATE NOCASE AND isDead=1 ORDER BY id LIMIT 2")){
                        p.setString(1,world());p.setString(2,parts[1]);
                        try(ResultSet r=p.executeQuery()){
                            if(!r.next())return "No dead character found for this username.";
                            id=r.getInt(1);
                            if(r.next())return "Multiple dead characters found. Use /revive @<characterID> [radius].";
                        }
                    }
                }
                result=offlineExecute(id,"reviveWithInventoryConfigured","",Integer.toString(radius));
            }
            System.out.println("[ZLE] Admin revival by "+(connection==null?"server console":text(call(connection,"getUserName")))+": "+text(parts[1])+"; "+result);
            return result;
        }catch(Exception e){
            Throwable cause=e instanceof InvocationTargetException&&e.getCause()!=null?e.getCause():e;
            String message=cause.getMessage();
            return "Revival failed: "+(message==null?cause.getClass().getSimpleName():message);
        }
    }
    private static void collect(Object inventory,List<Object> items,int depth)throws Exception{
        if(depth>8||items.size()>=2000)return;
        for(Object item:list(call(inventory,"getItems"))){
            if(items.size()>=2000)return;items.add(item);
            if(type("zombie.inventory.types.InventoryContainer").isInstance(item))collect(call(item,"getInventory"),items,depth+1);
        }
    }
    private static Object scriptManager()throws Exception{return field("zombie.scripting.ScriptManager","instance");}
    private static boolean spawnableVehicle(Object script)throws Exception{
        if(script==null)return false;
        String id=identity(call(script,"getFullName"));if(!id.matches("[A-Za-z0-9_-]+\\.[A-Za-z0-9_-]+"))return false;
        Object model=call(script,"getModel");return model!=null&&!identity(call(model,"getFile")).isEmpty();
    }
    private static String vehicleRegistry(String value)throws Exception{
        int offset=bounded(value,0,1000000);Object manager=scriptManager(),fs=field("zombie.ZomboidFileSystem","instance");
        TreeMap<String,Object> registered=new TreeMap<>();
        for(Object script:list(call(manager,"getAllVehicleScripts")))if(spawnableVehicle(script))registered.put(identity(call(script,"getFullName")),script);
        List<String> rows=new ArrayList<>();int index=0;
        for(Map.Entry<String,Object> entry:registered.entrySet()){
            if(index++<offset)continue;if(rows.size()>=100)break;
            Object script=entry.getValue();String mod;
            try{mod=identity(call(fs,"getModIdForFile",identity(call(script,"getFileName"))));if(mod.isEmpty())mod="Grundspiel";}catch(Exception e){mod="<untrusted>";}
            String model=identity(call(call(script,"getModel"),"getFile")),skin="";
            try{if(number(call(script,"getSkinCount"))>0){Object first=call(script,"getSkin",0);if(first!=null)skin=identity(first.getClass().getField("texture").get(first));}}catch(Exception ignored){}
            rows.add(row(entry.getKey(),mod,model,skin));
        }
        return String.join("\n",rows);
    }
    private static String spawnVehicle(Object player,String id)throws Exception{
        Object manager=scriptManager(),script=call(manager,"getVehicle",id);
        if(!spawnableVehicle(script)||!id.equals(identity(call(script,"getFullName"))))throw new IllegalArgumentException("Vehicle is not registered on this server");
        String username=identity(call(player,"getUsername"));if(username.isEmpty()||username.chars().anyMatch(c->Character.isISOControl(c)||c=='"'||c=='\\'))throw new IllegalArgumentException("Invalid player name");
        String result=identity(stat(SERVER,"zleOriginalRcon","addvehicle \""+id+"\" \""+username+"\""));
        if(!result.equals("Vehicle spawned"))throw new IllegalStateException(result.isEmpty()?"Vehicle spawn failed":result);
        return result;
    }
    private static void queuePlayerSave(Object player)throws Exception{
        Object connection=stat(SERVER,"getConnectionFromPlayer",player);
        if(connection==null)throw new IllegalStateException("Player connection unavailable");
        int slot=number(call(player,"getIndex"));
        if(slot<0||slot>=4)throw new IllegalStateException("Invalid player save slot");
        Object db=database();
        synchronized(db){
            call(db,"serverUpdateNetworkCharacter",player,slot,connection);
        }
    }
    private static void packet(Object player,String packet,Object... args)throws Exception{
        Object packetType=field("zombie.network.PacketTypes$PacketType",packet);
        stat("zombie.network.packets.INetworkPacket","send",player,packetType,args);
    }
    private static Object find(List<?> values,String id,String name)throws Exception{
        for(Object item:values)if(id.equals(String.valueOf(call(item,name))))return item;
        throw new IllegalArgumentException("Entry not found");
    }
    private static int bounded(String value,int min,int max){int n=Integer.parseInt(value);if(n<min||n>max)throw new IllegalArgumentException("Value outside "+min+".."+max);return n;}
    private static Object database()throws Exception{
        Object db=stat("zombie.savefile.ServerPlayerDB","getInstance");
        if(db==null)throw new IllegalStateException("Character database unavailable");
        Class<?> cls=db.getClass();
        if(!Modifier.isSynchronized(cls.getMethod("process").getModifiers())||
           !Modifier.isSynchronized(cls.getMethod("serverLoadNetworkCharacter",int.class,String.class).getModifiers()))
            throw new IllegalStateException("Database coordination unavailable; offline editing disabled");
        return db;
    }
    private static Connection connection(Object db)throws Exception{
        Connection c=(Connection)db.getClass().getField("conn").get(db);
        if(c==null||c.isClosed()||c.getAutoCommit())throw new IllegalStateException("Character database unavailable");
        return c;
    }
    private static String world()throws Exception{return (String)stat("zombie.core.Core","gameSaveWorld");}
    private static boolean online(String user,String split)throws Exception{
        for(Object p:list(stat(SERVER,"getPlayers"))){
            String name=String.valueOf(call(p,"getUsername"));
            if(name.equalsIgnoreCase(user)||name.equalsIgnoreCase(split))return true;
        }
        Map<?,?> connections=(Map<?,?>)field(SERVER,"UserNameToPlayerMap");
        for(Object name:connections.keySet())if(String.valueOf(name).equalsIgnoreCase(user)||String.valueOf(name).equalsIgnoreCase(split))return true;
        return false;
    }
    private static void noPending(Object db,String user,String split,String steam)throws Exception{
        Field queueField=db.getClass().getDeclaredField("charactersToSave");queueField.setAccessible(true);
        Iterable<?> queue=(Iterable<?>)queueField.get(db);
        for(Object entry:queue){
            Class<?> cls=entry.getClass();Field u=cls.getDeclaredField("username"),s=cls.getDeclaredField("splitUsername"),t=cls.getDeclaredField("steamid");
            u.setAccessible(true);s.setAccessible(true);t.setAccessible(true);
            if(user.equalsIgnoreCase(String.valueOf(u.get(entry)))||split.equalsIgnoreCase(String.valueOf(s.get(entry)))||(!steam.isEmpty()&&steam.equals(String.valueOf(t.get(entry)))))
                throw new IllegalStateException("Player save pending; wait and retry");
        }
    }
    private static String offlineRoster(String value)throws Exception{
        int offset=bounded(value,0,1000000);Object db=database();List<String> rows=new ArrayList<>();
        synchronized(db){
            Connection c=connection(db);
            try(PreparedStatement p=c.prepareStatement("SELECT id,username,name,playerIndex,isDead,splitUsername FROM networkPlayers WHERE world=? ORDER BY username,playerIndex,id LIMIT 100 OFFSET ?")){
                p.setString(1,world());p.setInt(2,offset);
                try(ResultSet r=p.executeQuery()){
                    while(r.next()){String user=Objects.toString(r.getString(2),""),split=Objects.toString(r.getString(6),"");boolean connected=online(user,split);String state=r.getBoolean(5)?(connected?"Dead online":"Dead"):connected?"Online":"Offline";rows.add(row(r.getInt(1),user,r.getString(3),r.getInt(4),state));}
                }
            }
        }
        return String.join("\n",rows);
    }
    private static Object loadDetached(byte[] data,int version,int slot,boolean allowDead)throws Exception{
        Class<?> worldType=type("zombie.iso.IsoWorld");Object w=worldType.getField("instance").get(null);
        Object cell=worldType.getField("currentCell").get(w);
        Object player=type("zombie.characters.IsoPlayer").getConstructor(type("zombie.iso.IsoCell")).newInstance(cell);
        try{
            player.getClass().getField("serverPlayerIndex").setInt(player,slot);
            call(player,"load",ByteBuffer.wrap(data),version);
            player.getClass().getField("remote").setBoolean(player,true);
            if(!allowDead&&Boolean.TRUE.equals(call(player,"isDead")))throw new IllegalStateException("Character dead");
            return player;
        }finally{
            // The object is only used for serialization, never added to the active player collection.
            for(String collection:new String[]{"getObjectList","getAddList","getRemoveList"}){
                Object objects=call(cell,collection);
                if(objects instanceof Collection)((Collection<?>)objects).remove(player);
            }
        }
    }
    private static byte[] serialize(Object player)throws Exception{
        ByteBuffer buffer=ByteBuffer.allocate(1048576);
        call(player,"save",buffer);
        return Arrays.copyOf(buffer.array(),buffer.position());
    }
    private static byte[] digest(byte[] data)throws Exception{return MessageDigest.getInstance("SHA-256").digest(data);}
    private static Object member(Object target,String name)throws Exception{Field f=target.getClass().getDeclaredField(name);f.setAccessible(true);return f.get(target);}
    private static String identity(Object value){return Objects.toString(value,"");}
    private static byte[] deathIdentity(String user,String split,int slot,int version,String character)throws Exception{
        ByteArrayOutputStream data=new ByteArrayOutputStream();
        try(DataOutputStream out=new DataOutputStream(data)){out.writeUTF(world());out.writeUTF(user);out.writeUTF(split);out.writeInt(slot);out.writeInt(version);out.writeUTF(character);}
        return digest(data.toByteArray());
    }
    private static Path deathFile(String user,int slot)throws Exception{
        if(user.isEmpty()||slot<0||slot>=4)throw new IllegalArgumentException("Invalid death backup identity");
        ByteArrayOutputStream data=new ByteArrayOutputStream();
        try(DataOutputStream out=new DataOutputStream(data)){out.writeUTF(world());out.writeUTF(user);out.writeInt(slot);}
        String key=Base64.getUrlEncoder().withoutPadding().encodeToString(digest(data.toByteArray()));
        Object fs=field("zombie.ZomboidFileSystem","instance");
        return Paths.get((String)call(fs,"getCurrentSaveDir"),"zle-death-backups",key+".bin");
    }
    private static final class DeathSnapshot{
        final byte[] data,bound,identity;final int count;
        DeathSnapshot(byte[] data,byte[] bound,byte[] identity,int count){this.data=data;this.bound=bound;this.identity=identity;this.count=count;}
        boolean unbound(){return Arrays.equals(bound,new byte[32]);}
    }
    private static DeathSnapshot readDeath(Path file)throws Exception{
        if(!Files.isRegularFile(file)||Files.size(file)>MAX_CHARACTER+128)return null;
        try(DataInputStream in=new DataInputStream(new BufferedInputStream(Files.newInputStream(file)))){
            if(in.readInt()!=DEATH_MAGIC)throw new IOException("Invalid death backup");
            int count=in.readInt(),length=in.readInt();if(count<0||count>100000||length<1||length>MAX_CHARACTER)throw new IOException("Invalid death backup length");
            byte[] bound=new byte[32],identity=new byte[32],hash=new byte[32],data=new byte[length];in.readFully(bound);in.readFully(identity);in.readFully(hash);in.readFully(data);
            if(in.read()!=-1||!MessageDigest.isEqual(hash,digest(data)))throw new IOException("Death backup checksum mismatch");
            return new DeathSnapshot(data,bound,identity,count);
        }
    }
    private static void writeDeath(Path file,DeathSnapshot snapshot)throws Exception{
        Files.createDirectories(file.getParent());Path temp=Files.createTempFile(file.getParent(),"death-",".tmp");
        try{
            try(DataOutputStream out=new DataOutputStream(new BufferedOutputStream(Files.newOutputStream(temp)))){
                out.writeInt(DEATH_MAGIC);out.writeInt(snapshot.count);out.writeInt(snapshot.data.length);out.write(snapshot.bound);out.write(snapshot.identity);out.write(digest(snapshot.data));out.write(snapshot.data);
            }
            try{Files.move(temp,file,StandardCopyOption.ATOMIC_MOVE,StandardCopyOption.REPLACE_EXISTING);}
            catch(AtomicMoveNotSupportedException e){Files.move(temp,file,StandardCopyOption.REPLACE_EXISTING);}
        }finally{Files.deleteIfExists(temp);}
    }
    private static List<Object> allInventoryItems(Object player)throws Exception{
        List<Object> items=new ArrayList<>();Deque<Object> containers=new ArrayDeque<>();Set<Object> seen=Collections.newSetFromMap(new IdentityHashMap<>());
        Class<?> nested=type("zombie.inventory.types.InventoryContainer");containers.add(call(player,"getInventory"));
        while(!containers.isEmpty()){
            Object container=containers.removeFirst();if(!seen.add(container))throw new IOException("Cyclic inventory");
            for(Object item:list(call(container,"getItems"))){
                if(items.size()>=100000)throw new IOException("Inventory too large for death backup");
                items.add(item);if(nested.isInstance(item))containers.add(call(item,"getInventory"));
            }
        }
        return items;
    }
    public static void captureDeath(Object player){
        try{
            if(player==null||!humanPlayers.get(player.getClass())||!Boolean.TRUE.equals(field(SERVER,"server")))return;
            Field corpse=type("zombie.characters.IsoGameCharacter").getDeclaredField("diedBody");corpse.setAccessible(true);if(corpse.get(player)!=null)return;
            synchronized(capturedPlayers){if(capturedPlayers.contains(player))return;}
            Object connection=stat(SERVER,"getConnectionFromPlayer",player);if(connection==null)return;
            String user=identity(call(connection,"getUserName")),split=identity(call(player,"getUsername"));int slot=number(call(player,"getIndex")),version=number(stat("zombie.iso.IsoWorld","getWorldVersion"));
            try{Object connected=connection.getClass().getField("players").get(connection);if(connected!=null)for(int i=0;i<java.lang.reflect.Array.getLength(connected);i++)if(java.lang.reflect.Array.get(connected,i)==player){slot=i;break;}}catch(NoSuchFieldException ignored){}
            Object descriptor=call(player,"getDescriptor");String character=identity(call(descriptor,"getForename"))+" "+identity(call(descriptor,"getSurname"));
            Path file=deathFile(user,slot);byte[] identity=deathIdentity(user,split,slot,version,character);
            synchronized(capturedDeaths){
                Files.deleteIfExists(file);capturedDeaths.remove(file);
                int count=allInventoryItems(player).size();byte[] snapshot=serialize(player);if(snapshot.length==0)throw new IOException("Empty death backup");
                writeDeath(file,new DeathSnapshot(snapshot,new byte[32],identity,count));capturedDeaths.add(file);
                if(capturedDeaths.size()>1024)capturedDeaths.remove(capturedDeaths.iterator().next());
            }
            synchronized(capturedPlayers){capturedPlayers.add(player);}
            System.out.println("[ZLE] Death inventory checkpoint captured.");
        }catch(Throwable e){System.err.println("[ZLE] Death inventory checkpoint failed: "+e);}
    }
    public static void bindDeathSave(Object data){
        try{
            boolean dead=Boolean.TRUE.equals(member(data,"isDead"));
            if(!dead){
                synchronized(capturedDeaths){
                    if(capturedDeaths.isEmpty())return;
                    Path file=deathFile(identity(member(data,"username")),number(member(data,"playerIndex")));
                    if(capturedDeaths.contains(file)){DeathSnapshot snapshot=readDeath(file);if(snapshot!=null&&!snapshot.unbound())capturedDeaths.remove(file);}
                }
                return;
            }
            byte[] saved=(byte[])member(data,"buffer");if(saved==null||saved.length==0||saved.length>MAX_CHARACTER)return;
            String user=identity(member(data,"username"));int slot=number(member(data,"playerIndex"));
            Path file=deathFile(user,slot);byte[] identity=deathIdentity(user,identity(member(data,"splitUsername")),slot,number(member(data,"worldVersion")),identity(member(data,"playerName")));
            synchronized(capturedDeaths){
                DeathSnapshot snapshot=readDeath(file);if(snapshot==null||!MessageDigest.isEqual(snapshot.identity,identity)||(!snapshot.unbound()&&!capturedDeaths.contains(file)))return;
                byte[] hash=digest(saved);if(MessageDigest.isEqual(snapshot.bound,hash))return;
                writeDeath(file,new DeathSnapshot(snapshot.data,hash,snapshot.identity,snapshot.count));
                if(snapshot.unbound())System.out.println("[ZLE] Death inventory ready for revival ("+snapshot.count+" items).");
            }
        }catch(Throwable e){System.err.println("[ZLE] Death save binding failed: "+e);}
    }
    private static int refreshRestoredItemIds(Object player,int expected)throws Exception{
        List<Object> items=allInventoryItems(player);if(items.size()!=expected)throw new IOException("Death inventory incomplete; check installed mods");
        Set<Integer> ids=new HashSet<>();for(Object item:items)ids.add(number(call(item,"getID")));
        for(Object item:items){int id;do{id=number(stat("zombie.core.random.Rand","Next",2146250223))+1233423;}while(!ids.add(id));call(item,"setID",id);}
        return items.size();
    }
    private static void backup(int id,int version,byte[] original)throws Exception{
        Object fs=field("zombie.ZomboidFileSystem","instance");
        Path directory=Paths.get((String)call(fs,"getCurrentSaveDir"),"zle-backups");
        Files.createDirectories(directory);
        Path file=directory.resolve("character-"+id+"-v"+version+"-"+System.currentTimeMillis()+"-"+UUID.randomUUID()+".bin");
        Files.write(file,original,StandardOpenOption.CREATE_NEW,StandardOpenOption.WRITE);
    }
    private static final class RevivalZone {
        final int id,slot,radius;final String world,user,split;final double x,y,z;
        long firstClear,connectedAt,finishAt;int removed;boolean initialDone,finished;
        RevivalZone(int id,String world,String user,String split,int slot,double x,double y,double z,int radius){
            this.id=id;this.world=world;this.user=user;this.split=split;this.slot=slot;this.x=x;this.y=y;this.z=z;this.radius=radius;
        }
        double distanceSquared(double a,double b){double dx=a-x,dy=b-y;return dx*dx+dy*dy;}
        boolean contains(double a,double b){return distanceSquared(a,b)<=(double)radius*radius;}
    }
    private static final class NearbyZombie {
        final Object zombie;final double x,y,distance;
        NearbyZombie(Object zombie,double x,double y,double distance){this.zombie=zombie;this.x=x;this.y=y;this.distance=distance;}
    }
    private static double coordinate(Object player,String method)throws Exception{
        double value=((Number)call(player,method)).doubleValue();if(!Double.isFinite(value)||Math.abs(value)>1000000)throw new IOException("Invalid revival position");return value;
    }
    private static void persistRevivalZone(Connection c,RevivalZone zone)throws SQLException{
        try(Statement st=c.createStatement()){
            st.executeUpdate("CREATE TABLE IF NOT EXISTS zleReviveZones (world TEXT NOT NULL, id INTEGER NOT NULL, username TEXT NOT NULL, splitUsername TEXT NOT NULL, playerIndex INTEGER NOT NULL, x REAL NOT NULL, y REAL NOT NULL, z REAL NOT NULL, radius INTEGER NOT NULL DEFAULT 100, PRIMARY KEY(world,id))");
            if(!hasRevivalRadius(c))st.executeUpdate("ALTER TABLE zleReviveZones ADD COLUMN radius INTEGER NOT NULL DEFAULT 100");
        }
        try(PreparedStatement p=c.prepareStatement("INSERT OR REPLACE INTO zleReviveZones(world,id,username,splitUsername,playerIndex,x,y,z,radius) VALUES(?,?,?,?,?,?,?,?,?)")){
            p.setString(1,zone.world);p.setInt(2,zone.id);p.setString(3,zone.user);p.setString(4,zone.split);p.setInt(5,zone.slot);p.setDouble(6,zone.x);p.setDouble(7,zone.y);p.setDouble(8,zone.z);p.setInt(9,zone.radius);p.executeUpdate();
        }
    }
    private static boolean hasRevivalTable(Connection c)throws SQLException{
        try(PreparedStatement p=c.prepareStatement("SELECT 1 FROM sqlite_master WHERE type='table' AND name='zleReviveZones'")){try(ResultSet r=p.executeQuery()){return r.next();}}
    }
    private static boolean hasRevivalRadius(Connection c)throws SQLException{
        try(Statement st=c.createStatement();ResultSet r=st.executeQuery("PRAGMA table_info(zleReviveZones)")){while(r.next())if("radius".equalsIgnoreCase(r.getString("name")))return true;return false;}
    }
    private static void cancelRevivalZone(Connection c,String world,int id)throws SQLException{
        if(!hasRevivalTable(c))return;
        try(PreparedStatement p=c.prepareStatement("DELETE FROM zleReviveZones WHERE world=? AND id=?")){p.setString(1,world);p.setInt(2,id);p.executeUpdate();}
    }
    private static void loadRevivalZones()throws Exception{
        Object db=database();synchronized(db){
            Connection c=connection(db);
            if(!hasRevivalTable(c)){revivalZonesLoaded=true;return;}
            String radiusColumn=hasRevivalRadius(c)?"z.radius":"100";
            try(PreparedStatement p=c.prepareStatement("SELECT z.id,z.world,z.username,z.splitUsername,z.playerIndex,z.x,z.y,z.z,"+radiusColumn+" FROM zleReviveZones z JOIN networkPlayers n ON n.id=z.id AND n.world=z.world AND n.username=z.username AND n.playerIndex=z.playerIndex WHERE z.world=? AND COALESCE(n.isDead,0)=0")){
                p.setString(1,world());try(ResultSet r=p.executeQuery()){
                    while(r.next()){int radius=r.getInt(9);if(radius<1||radius>MAX_REVIVE_RADIUS)continue;RevivalZone zone=new RevivalZone(r.getInt(1),r.getString(2),r.getString(3),r.getString(4),r.getInt(5),r.getDouble(6),r.getDouble(7),r.getDouble(8),radius);revivalZones.putIfAbsent(zone.id,zone);}
                }
            }
            revivalZonesLoaded=true;
        }
    }
    private static void completeRevivalZone(RevivalZone zone)throws Exception{
        Object db=database();synchronized(db){
            if(revivalZones.get(zone.id)!=zone)return;
            Connection c=connection(db);
            Savepoint savepoint=c.setSavepoint();
            try(PreparedStatement p=c.prepareStatement("DELETE FROM zleReviveZones WHERE world=? AND id=? AND username=? AND playerIndex=? AND x=? AND y=? AND z=?")){
                p.setString(1,zone.world);p.setInt(2,zone.id);p.setString(3,zone.user);p.setInt(4,zone.slot);p.setDouble(5,zone.x);p.setDouble(6,zone.y);p.setDouble(7,zone.z);p.executeUpdate();c.commit();
            }catch(Exception e){try{c.rollback(savepoint);}catch(SQLException rollback){e.addSuppressed(rollback);}throw e;}
            revivalZones.remove(zone.id,zone);
        }
        System.out.println("[ZLE] Revival zombie clearance completed: "+zone.removed+" zombies in "+zone.radius+" tiles.");
    }
    private static Object matchingPlayer(RevivalZone zone,List<?> players)throws Exception{
        for(Object player:players){
            String name=identity(call(player,"getUsername"));if(!name.equalsIgnoreCase(zone.user)&&!name.equalsIgnoreCase(zone.split))continue;
            if(number(call(player,"getIndex"))==zone.slot&&!Boolean.TRUE.equals(call(player,"isDead")))return player;
        }
        return null;
    }
    private static boolean clearLoadedZombies(Object cell,List<RevivalZone> active)throws Exception{
        Class<?> zombieType=type("zombie.characters.IsoZombie");Object packer=stat("zombie.popman.NetworkZombiePacker","getInstance");
        Method getX=zombieType.getMethod("getX"),getY=zombieType.getMethod("getY"),isDead=zombieType.getMethod("isDead"),reanimated=zombieType.getMethod("isReanimatedPlayer"),removeWorld=zombieType.getMethod("removeFromWorld"),removeSquare=zombieType.getMethod("removeFromSquare");
        Method removeNetwork=packer.getClass().getMethod("deleteZombie",zombieType),kill=zombieType.getMethod("Kill",type("zombie.characters.IsoGameCharacter")),die=zombieType.getMethod("die");
        List<NearbyZombie> candidates=new ArrayList<>();List<?> zombies=new ArrayList<>(list(call(cell,"getZombieList")));
        for(Object zombie:zombies){
            if(!zombieType.isInstance(zombie))continue;
            double x=((Number)getX.invoke(zombie)).doubleValue(),y=((Number)getY.invoke(zombie)).doubleValue();
            double distance=Double.POSITIVE_INFINITY;for(RevivalZone zone:active)if(zone.contains(x,y))distance=Math.min(distance,zone.distanceSquared(x,y));
            if(Double.isFinite(distance)&&!Boolean.TRUE.equals(isDead.invoke(zombie)))candidates.add(new NearbyZombie(zombie,x,y,distance));
        }
        candidates.sort(Comparator.comparingDouble(candidate->candidate.distance));
        for(int i=0;i<Math.min(CLEAR_BATCH,candidates.size());i++){
            NearbyZombie candidate=candidates.get(i);Object zombie=candidate.zombie;
            // The game's normal admin-removal path also unregisters ordinary zombies from the population and clients.
            try{
                if(Boolean.TRUE.equals(reanimated.invoke(zombie))){kill.invoke(zombie,new Object[]{null});die.invoke(zombie);}
                else{removeNetwork.invoke(packer,zombie);removeWorld.invoke(zombie);removeSquare.invoke(zombie);}
                for(RevivalZone zone:active)if(zone.contains(candidate.x,candidate.y))zone.removed++;
            }catch(Exception e){long now=System.nanoTime();if(lastRevivalError==0||now-lastRevivalError>10*WAIT_INTERVAL){lastRevivalError=now;System.err.println("[ZLE] Could not clear zombie: "+e);}}
        }
        return candidates.size()>CLEAR_BATCH;
    }
    public static void clearRevivalZones(Object population){
        if(revivalZonesLoaded&&revivalZones.isEmpty())return;
        long now=System.nanoTime();if(nextRevivalCheck!=0&&now-nextRevivalCheck<0)return;nextRevivalCheck=now+WAIT_INTERVAL;
        try{
            if(!Boolean.TRUE.equals(field(SERVER,"server")))return;
            if(!revivalZonesLoaded&&(nextRevivalLoad==0||now-nextRevivalLoad>=0)){nextRevivalLoad=now+5*WAIT_INTERVAL;loadRevivalZones();}
            if(revivalZones.isEmpty())return;
            Object worldObject=field("zombie.iso.IsoWorld","instance"),cell=worldObject.getClass().getField("currentCell").get(worldObject);if(cell==null)return;
            List<?> players=list(stat(SERVER,"getPlayers"));List<RevivalZone> active=new ArrayList<>();
            for(RevivalZone zone:revivalZones.values()){
                if(zone.finished){completeRevivalZone(zone);continue;}
                if(zone.firstClear==0)zone.firstClear=now;
                if(zone.connectedAt==0){Object player=matchingPlayer(zone,players);if(player!=null){zone.connectedAt=now;double tolerance=Math.max(DEFAULT_REVIVE_RADIUS,zone.radius);if(zone.distanceSquared(coordinate(player,"getX"),coordinate(player,"getY"))>tolerance*tolerance)zone.finishAt=now;}}
                if(zone.connectedAt!=0&&zone.finishAt==0){
                    Object square=call(cell,"getGridSquare",(int)Math.floor(zone.x),(int)Math.floor(zone.y),(int)Math.floor(zone.z));
                    if(square!=null)zone.finishAt=now+LOGIN_CLEAR_TIME;else if(now-zone.connectedAt>=30*WAIT_INTERVAL)zone.finishAt=now;
                }
                if(!zone.initialDone||zone.connectedAt!=0)active.add(zone);
            }
            if(active.isEmpty())return;nextRevivalCheck=now+CLEAR_INTERVAL;
            boolean more=clearLoadedZombies(cell,active);
            for(RevivalZone zone:active){
                if(!more||now-zone.firstClear>=LOGIN_CLEAR_TIME)zone.initialDone=true;
                if(zone.connectedAt!=0&&((zone.finishAt!=0&&now-zone.finishAt>=0&&!more)||now-zone.connectedAt>=MAX_CLEAR_TIME)){
                    zone.finished=true;completeRevivalZone(zone);
                }
            }
        }catch(Throwable e){if(lastRevivalError==0||now-lastRevivalError>10*WAIT_INTERVAL){lastRevivalError=now;System.err.println("[ZLE] Revival zombie clearance: "+e);}}
    }
    private static String offlineExecute(int id,String action,String key,String value)throws Exception{
        if(id<=0)throw new IllegalArgumentException("Invalid character ID");
        boolean configured=action.equals("reviveConfigured")||action.equals("reviveWithInventoryConfigured");
        boolean requireInventory=action.equals("reviveWithInventory")||action.equals("reviveWithInventoryConfigured");
        boolean revive=action.equals("revive")||requireInventory||configured;
        int radius=revive?(configured?bounded(value,0,MAX_REVIVE_RADIUS):DEFAULT_REVIVE_RADIUS):0;
        boolean read=Set.of("inventory","skills","traits","health").contains(action);
        if(!read&&!revive&&!Set.of("add","addMany","remove","condition","level","trait","heal","healPart","maxSkills","allTraits","allTraitsPositive").contains(action))throw new IllegalArgumentException("Unknown operation");
        Object db=database();
        synchronized(db){
            Connection c=connection(db);
            String currentWorld=world(),user,split,steam,character;
            int version,slot;boolean dead;byte[] original;
            try(PreparedStatement p=c.prepareStatement("SELECT username,splitUsername,steamid,playerIndex,worldversion,isDead,data,name FROM networkPlayers WHERE id=? AND world=?")){
                p.setInt(1,id);p.setString(2,currentWorld);
                try(ResultSet r=p.executeQuery()){
                    if(!r.next())throw new IllegalArgumentException("Character not found");
                    user=Objects.toString(r.getString(1),"");split=Objects.toString(r.getString(2),"");steam=Objects.toString(r.getString(3),"");slot=r.getInt(4);version=r.getInt(5);
                    dead=r.getBoolean(6);
                    if(dead!=revive)throw new IllegalStateException(dead?"Character is dead":"Character is already alive");
                    original=r.getBytes(7);
                    character=Objects.toString(r.getString(8),"");
                }
            }
            if(user.isEmpty()||online(user,split))throw new IllegalStateException(revive?"Character connected; disconnect before reviving":"Character online; use live editor");
            noPending(db,user,split,steam);
            if(original==null||original.length==0||original.length>1048576||version!=number(stat("zombie.iso.IsoWorld","getWorldVersion")))throw new IllegalStateException("Unsupported or outdated character data");
            Path deathPath=null;DeathSnapshot snapshot=null;
            if(revive){
                deathPath=deathFile(user,slot);
                synchronized(capturedDeaths){snapshot=readDeath(deathPath);}
                if(snapshot!=null&&(!MessageDigest.isEqual(snapshot.identity,deathIdentity(user,split,slot,version,character))||!MessageDigest.isEqual(snapshot.bound,digest(original))||snapshot.unbound()))snapshot=null;
                if(requireInventory&&snapshot==null)throw new IllegalStateException("No matching death inventory backup");
            }
            Object player=loadDetached(snapshot==null?original:snapshot.data,version,slot,revive);
            int restored=snapshot==null?-1:refreshRestoredItemIds(player,snapshot.count);
            String result=revive?reviveDetached(player):execute(player,action,key,value,true);
            if(read)return result;
            byte[] updated=serialize(player);
            if(updated.length==0)throw new IllegalStateException("Empty character data");
            // Revalidate the serialized data with the game's own loader before any database write.
            Object verified=loadDetached(updated,version,slot,false);
            if(revive)validateRevivalHealth(verified);
            if(restored>=0&&allInventoryItems(verified).size()!=restored)throw new IOException("Restored inventory failed save validation");
            RevivalZone zone=radius>0?new RevivalZone(id,currentWorld,user,split,slot,coordinate(verified,"getX"),coordinate(verified,"getY"),coordinate(verified,"getZ"),radius):null;
            if(online(user,split))throw new IllegalStateException("Character reconnected; edit cancelled");
            noPending(db,user,split,steam);
            backup(id,version,original);
            Savepoint savepoint=c.setSavepoint();
            try(PreparedStatement p=c.prepareStatement("UPDATE networkPlayers SET data=?,isDead=0 WHERE id=? AND world=? AND worldversion=? AND COALESCE(isDead,0)=? AND data=?")){
                p.setBytes(1,updated);p.setInt(2,id);p.setString(3,currentWorld);p.setInt(4,version);p.setBoolean(5,dead);p.setBytes(6,original);
                if(p.executeUpdate()!=1)throw new IllegalStateException("Character record changed; reload");
                if(zone!=null)persistRevivalZone(c,zone);
                else if(revive)cancelRevivalZone(c,currentWorld,id);
                c.commit();
            }catch(Exception e){try{c.rollback(savepoint);}catch(SQLException rollback){e.addSuppressed(rollback);}throw e;}
            if(revive){if(deathPath!=null)synchronized(capturedDeaths){capturedDeaths.remove(deathPath);}if(zone!=null)revivalZones.put(id,zone);else revivalZones.remove(id);
                return (restored>=0?"Character revived; inventory restored: "+restored+" items":"Character revived; no matching death inventory backup")+(zone==null?"; zombie clearance disabled":Agent.revivalProtectionHook?"; "+zone.radius+"m zombie clearance queued":"; zombie clearance hook unavailable");}
            return "Saved offline; applies at next login";
        }
    }
    private static String reviveDetached(Object player)throws Exception{
        Object body=call(player,"getBodyDamage");
        // Fire and sedative effects are saved independently of body-part damage.
        if(Boolean.TRUE.equals(call(player,"isOnFire")))call(player,"StopBurning");
        call(player,"setAsleep",false);
        call(player,"setForceWakeUpTime",-1.0f);
        call(player,"resetSleepingPillsTaken");
        call(player,"setSleepingTabletEffect",0.0f);
        call(player,"setSleepingTabletDelta",0.0f);
        call(body,"RestoreToFullHealth");
        Object stats=call(player,"getStats");
        call(stats,"resetStats");
        for(String stat:new String[]{"ZOMBIE_INFECTION","ZOMBIE_FEVER","POISON","FOOD_SICKNESS","SICKNESS","HUNGER","THIRST","PAIN"})
            call(stats,"set",field("zombie.characters.CharacterStat",stat),0.0f);
        call(body,"setInfected",false);
        call(body,"setIsFakeInfected",false);
        call(body,"setInfectionTime",-1.0f);
        call(body,"setInfectionMortalityDuration",-1.0f);
        call(body,"setBurntToDeath",false);
        call(player,"setHealth",100.0f);
        call(player,"setOnDeathDone",false);
        call(player,"setOnKillDone",false);
        call(player,"setReanim",false);
        call(player,"setReanimateTimer",0.0f);
        call(player,"setDeathDragDown",false);
        validateRevivalHealth(player);
        return "Character revived";
    }
    private static void validateRevivalHealth(Object player)throws Exception{
        Object body=call(player,"getBodyDamage");
        call(body,"calculateOverallHealth");
        double health=((Number)call(body,"getOverallBodyHealth")).doubleValue();
        if(!(health>=99.99)||Boolean.TRUE.equals(call(player,"isDead"))||Boolean.TRUE.equals(call(player,"isOnFire"))||
            Boolean.TRUE.equals(call(body,"IsInfected"))||Boolean.TRUE.equals(call(body,"IsFakeInfected"))||
            number(call(player,"getSleepingPillsTaken"))!=0)
            throw new IllegalStateException("Revival health validation failed; character data was not changed");
        Object stats=call(player,"getStats");
        for(String stat:new String[]{"ZOMBIE_INFECTION","ZOMBIE_FEVER","POISON","FOOD_SICKNESS","SICKNESS","HUNGER","THIRST","PAIN"})
            if(((Number)call(stats,"get",field("zombie.characters.CharacterStat",stat))).floatValue()!=0.0f)
                throw new IllegalStateException("Revival stat validation failed: "+stat);
        for(Object part:list(call(body,"getBodyParts")))
            if(!(((Number)call(part,"getHealth")).floatValue()>=99.99f)||Boolean.TRUE.equals(call(part,"bitten"))||
                Boolean.TRUE.equals(call(part,"bleeding"))||Boolean.TRUE.equals(call(part,"IsInfected")))
                throw new IllegalStateException("Revival wound validation failed; character data was not changed");
    }
    private static String bulk(Object player,String action,boolean offline)throws Exception{
        Object xp=call(player,"getXp");
        ByteBuffer snapshot=ByteBuffer.allocate(1048576);
        call(xp,"save",snapshot);snapshot.flip();
        Map<Object,Integer> previousLevels=new LinkedHashMap<>();
        Map<Object,Boolean> previousTraits=new LinkedHashMap<>();
        int changed=0;
        try{
            if(action.equals("maxSkills")){
                List<?> perks=list(field("zombie.characters.skills.PerkFactory","PerkList"));
                if(perks.size()>500)throw new IllegalStateException("Too many registered skills for a single operation");
                Object none=field("zombie.characters.skills.PerkFactory$Perks","None");
                Set<Object> handled=new HashSet<>();
                for(Object definition:perks){
                    if(call(definition,"getParent")==none)continue;
                    Object perk=call(definition,"getType");
                    if(!handled.add(perk))continue;
                    int oldLevel=number(call(player,"getPerkLevel",perk));
                    if(oldLevel!=10){previousLevels.put(perk,oldLevel);call(player,"setPerkLevelDebug",perk,10);changed++;}
                    call(xp,"setXPToLevel",perk,10);
                }
            }else{
                List<?> defs=list(stat("zombie.characters.traits.CharacterTraitDefinition","getTraits"));
                if(defs.size()>500)throw new IllegalStateException("Too many registered traits for a single operation");
                Object traits=call(player,"getCharacterTraits");Set<Object> handled=new HashSet<>();
                boolean positiveOnly=action.equals("allTraitsPositive");
                if(positiveOnly){
                    for(Object definition:defs){
                        if(number(call(definition,"getCost"))>=0)continue;
                        Object trait=call(definition,"getType");
                        if(!handled.add(trait)||!Boolean.TRUE.equals(call(traits,"get",trait)))continue;
                        previousTraits.put(trait,true);call(traits,"set",trait,false);
                        call(player,"modifyTraitXPBoost",trait,true);
                        changed++;
                    }
                }
                for(Object definition:defs){
                    if(positiveOnly&&number(call(definition,"getCost"))<=0)continue;
                    Object trait=call(definition,"getType");
                    if(!handled.add(trait)||Boolean.TRUE.equals(call(traits,"get",trait)))continue;
                    previousTraits.put(trait,false);call(traits,"set",trait,true);
                    call(player,"modifyTraitXPBoost",trait,false);
                    changed++;
                }
            }
            if(!offline)packet(player,"PlayerXp",player);
            return "Updated "+changed+" entries";
        }catch(Exception e){
            try{
                for(Map.Entry<Object,Integer> entry:previousLevels.entrySet())call(player,"setPerkLevelDebug",entry.getKey(),entry.getValue());
                if(!previousTraits.isEmpty()){
                    Object traits=call(player,"getCharacterTraits");
                    for(Map.Entry<Object,Boolean> entry:previousTraits.entrySet())call(traits,"set",entry.getKey(),entry.getValue());
                }
                snapshot.rewind();
                call(xp,"load",snapshot,number(stat("zombie.iso.IsoWorld","getWorldVersion")));
                if(!offline)packet(player,"PlayerXp",player);
            }catch(Exception rollback){e.addSuppressed(rollback);}
            throw e;
        }
    }
    private static String execute(Object player,String action,String key,String value,boolean offline)throws Exception{
        if(action.equals("maxSkills")||action.equals("allTraits")||action.equals("allTraitsPositive"))return bulk(player,action,offline);
        List<String> rows=new ArrayList<>();
        if(action.equals("add")||action.equals("addMany")){
            if(!key.matches("[A-Za-z0-9_-]+\\.[A-Za-z0-9_-]+"))throw new IllegalArgumentException("Invalid item ID");
            int count=action.equals("addMany")?bounded(value,1,100):1;
            Object inventory=call(player,"getInventory");
            List<Object> added=new ArrayList<>();
            try{
                for(int i=0;i<count;i++){
                    Object item=call(inventory,"AddItem",key);
                    if(item==null)throw new IllegalArgumentException("Unknown item ID");
                    added.add(item);
                }
            }catch(Exception e){
                for(Object item:added)try{call(inventory,"Remove",item);}catch(Exception rollback){e.addSuppressed(rollback);}
                throw e;
            }
            if(!offline){
                List<Object> sent=new ArrayList<>();
                try{for(Object item:added){sent.add(item);stat(SERVER,"sendAddItemToContainer",inventory,item);}}
                catch(Exception e){
                    for(Object item:added)try{call(inventory,"Remove",item);}catch(Exception rollback){e.addSuppressed(rollback);}
                    for(Object item:sent)try{stat(SERVER,"sendRemoveItemFromContainer",inventory,item);}catch(Exception rollback){e.addSuppressed(rollback);}
                    throw new IllegalStateException("Item synchronization failed. Reload the player before retrying.",e);
                }
            }
            return "Added "+added.size()+" items";
        }
        if(action.equals("inventory")||action.equals("remove")||action.equals("condition")){
            List<Object> items=new ArrayList<>();collect(call(player,"getInventory"),items,0);
            if(action.equals("inventory")){
                int offset=bounded(value,0,2000);
                for(int i=offset;i<Math.min(offset+100,items.size());i++){
                    Object item=items.get(i);
                    rows.add(row(call(item,"getID"),call(item,"getName"),call(item,"getFullType"),call(item,"getCondition"),call(item,"getConditionMax"),call(item,"isEquipped")));
                }
                return String.join("\n",rows);
            }
            Object item=find(items,key,"getID"), container=call(item,"getContainer");
            if(container==null)throw new IllegalArgumentException("Item no longer in inventory");
            if(action.equals("remove")){
                if(Boolean.TRUE.equals(call(item,"isEquipped"))||item==call(player,"getPrimaryHandItem")||item==call(player,"getSecondaryHandItem"))throw new IllegalArgumentException("Unequip item first");
                if(type("zombie.inventory.types.InventoryContainer").isInstance(item)&&!list(call(call(item,"getInventory"),"getItems")).isEmpty())throw new IllegalArgumentException("Empty container first");
                if(!offline)stat(SERVER,"sendRemoveItemFromContainer",container,item);call(container,"Remove",item);
            }else{
                int condition=bounded(value,0,number(call(item,"getConditionMax")));
                call(item,"setCondition",condition);if(!offline)packet(player,"SyncItemFields",player,item);
            }
            return "Applied";
        }
        if(action.equals("skills")||action.equals("level")){
            List<?> perks=list(field("zombie.characters.skills.PerkFactory","PerkList"));
            Object xp=call(player,"getXp");
            Object none=field("zombie.characters.skills.PerkFactory$Perks","None");
            if(action.equals("skills")){
                for(Object perk:perks){if(call(perk,"getParent")==none)continue;Object p=call(perk,"getType");
                    rows.add(row(call(perk,"getId"),call(perk,"getName"),call(player,"getPerkLevel",p),call(xp,"getXP",p)));}
                return String.join("\n",rows);
            }
            Object definition=find(perks,key,"getId");
            if(call(definition,"getParent")==none)throw new IllegalArgumentException("Not a skill");
            Object perk=call(definition,"getType");int target=bounded(value,0,10),current=number(call(player,"getPerkLevel",perk));
            if(offline)call(player,"setPerkLevelDebug",perk,target);else for(int i=0;i<Math.abs(target-current);i++){if(target>current)call(player,"LevelPerk",perk,false);else call(player,"LoseLevel",perk);}
            call(xp,"setXPToLevel",perk,target);if(!offline)packet(player,"PlayerXp",player);return "Applied";
        }
        if(action.equals("traits")||action.equals("trait")){
            List<?> defs=list(stat("zombie.characters.traits.CharacterTraitDefinition","getTraits"));
            Object traits=call(player,"getCharacterTraits");
            if(action.equals("traits")){
                for(Object def:defs){Object t=call(def,"getType");rows.add(row(t,call(def,"getUIName"),call(traits,"get",t),call(def,"getCost")));if(rows.size()>=500)break;}
                return String.join("\n",rows);
            }
            Object trait=null;
            for(Object def:defs){Object t=call(def,"getType");if(t.toString().equals(key)){trait=t;break;}}
            if(trait==null||(!value.equals("true")&&!value.equals("false")))throw new IllegalArgumentException("Unknown trait or value");
            boolean desired=Boolean.parseBoolean(value);
            if(!Boolean.valueOf(desired).equals(call(traits,"get",trait))){
                call(traits,"set",trait,desired);call(player,"modifyTraitXPBoost",trait,!desired);
            }
            if(!offline)packet(player,"PlayerXp",player);return "Applied";
        }
        Object body=call(player,"getBodyDamage");
        List<?> parts=list(call(body,"getBodyParts"));
        if(action.equals("health")){
            rows.add(row("total","Overall",call(body,"getOverallBodyHealth"),call(body,"IsInfected")));
            for(int i=0;i<parts.size();i++){Object part=parts.get(i);rows.add(row(i,call(part,"getType"),call(part,"getHealth"),call(part,"bleeding"),call(part,"bitten"),call(part,"scratched"),call(part,"isInfectedWound")));}
            return String.join("\n",rows);
        }
        if(action.equals("heal")||action.equals("healPart")){
            if(action.equals("heal")){call(body,"RestoreToFullHealth");if(!offline)for(Object part:parts)packet(player,"BodyPartSync",part,0xFFFFFFFFFFFL);}
            else{Object part=parts.get(bounded(key,0,parts.size()-1));call(part,"RestoreToFullHealth");if(!offline)packet(player,"BodyPartSync",part,0xFFFFFFFFFFFL);}
            call(body,"calculateOverallHealth");return "Applied";
        }
        throw new IllegalArgumentException("Unknown operation");
    }
}








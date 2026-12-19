package zle;
import java.io.*;
import java.lang.instrument.*;
import java.security.*;
import java.util.*;

public final class Agent {
    static volatile boolean revivalProtectionHook;
    public static void premain(String args, Instrumentation inst) {
        try {
            inst.addTransformer(new Hook());
            System.out.println("[ZLE] Server agent installed; awaiting GameServer RCON.");
        }catch(Throwable e){System.err.println("[ZLE] Agent could not initialize: "+e);}
    }
    static final class Hook implements ClassFileTransformer {
        public byte[] transform(ClassLoader loader,String name,Class<?> redef,ProtectionDomain domain,byte[] bytes) {
            if("zombie/popman/ZombiePopulationManager".equals(name)){
                try{byte[] result=wrapDeathHook(bytes,"updateMain","()V","clearRevivalZones",new byte[]{0x2a},1,1,0xb1,true);revivalProtectionHook=true;System.out.println("[ZLE] Revival zombie protection ready.");return result;}
                catch(Throwable e){System.err.println("[ZLE] Revival zombie protection unavailable: "+e);return null;}
            }
            if("zombie/characters/IsoGameCharacter".equals(name)){
                try{
                    byte[] result=wrapDeathHook(bytes,"Kill","(Lzombie/characters/IsoGameCharacter;Lzombie/inventory/types/HandWeapon;ZLzombie/characters/CharacterDiedListener;)V","captureDeath",new byte[]{0x2a,0x2b,0x2c,0x1d,0x19,0x04},5,5,0xb1);
                    result=wrapDeathHook(result,"becomeCorpse","()Lzombie/iso/objects/IsoDeadBody;","captureDeath",new byte[]{0x2a},1,1,0xb0);
                    System.out.println("[ZLE] Death inventory checkpoint ready.");return result;
                }catch(Throwable e){System.err.println("[ZLE] Death inventory checkpoint unavailable: "+e);return null;}
            }
            if("zombie/savefile/ServerPlayerDB".equals(name)){
                try{byte[] result=lockDatabase(bytes);System.out.println("[ZLE] Character database coordination ready.");
                    try{result=wrapDeathHook(result,"serverUpdateNetworkCharacterInt","(Lzombie/savefile/ServerPlayerDB$NetworkCharacterData;)V","bindDeathSave",new byte[]{0x2a,0x2b},2,2,0xb1);System.out.println("[ZLE] Death save binding ready.");}
                    catch(Throwable e){System.err.println("[ZLE] Death save binding unavailable: "+e);}
                    return result;}
                catch(Throwable e){System.err.println("[ZLE] Offline editing unavailable: "+e);return null;}
            }
            if(!"zombie/network/GameServer".equals(name))return null;
            try{
                byte[] result=patch(bytes);
                System.out.println("[ZLE] RCON extension ready.");
                try{result=patchCommand(result,true);System.out.println("[ZLE] Admin revival command ready.");}catch(IOException e){System.err.println("[ZLE] Admin revival command unavailable: "+e);}
                return result;
            }catch(Throwable e){System.err.println("[ZLE] RCON hook skipped: "+e);return null;}
        }
    }
    private static void skip(DataInputStream in,int bytes)throws IOException{
        if(bytes<0)throw new IOException("Invalid class file");
        while(bytes>0){int amount=in.skipBytes(bytes);if(amount<=0)throw new EOFException();bytes-=amount;}
    }
    private static void attributes(DataInputStream in)throws IOException{
        int count=in.readUnsignedShort();
        for(int i=0;i<count;i++){in.readUnsignedShort();skip(in,in.readInt());}
    }
    private static int pos(byte[] bytes,DataInputStream in)throws IOException{return bytes.length-in.available();}
    static byte[] wrapDeathHook(byte[] bytes,String method,String descriptor,String callback,byte[] loadArgs,int stack,int locals,int returnOpcode)throws IOException{
        return wrapDeathHook(bytes,method,descriptor,callback,loadArgs,stack,locals,returnOpcode,false);
    }
    static byte[] wrapDeathHook(byte[] bytes,String method,String descriptor,String callback,byte[] loadArgs,int stack,int locals,int returnOpcode,boolean after)throws IOException{
        if(after&&returnOpcode!=0xb1)throw new IOException("After-hook requires a void target");
        DataInputStream in=new DataInputStream(new ByteArrayInputStream(bytes));
        if(in.readInt()!=0xCAFEBABE)throw new IOException("Invalid class");
        skip(in,4);int count=in.readUnsignedShort();if(count>65525)throw new IOException("Constant pool full");String[] utf=new String[count];
        for(int i=1;i<count;i++){
            switch(in.readUnsignedByte()){
                case 1:utf[i]=in.readUTF();break;
                case 3:case 4:skip(in,4);break;
                case 5:case 6:skip(in,8);i++;break;
                case 7:case 8:case 16:case 19:case 20:skip(in,2);break;
                case 9:case 10:case 11:case 12:case 17:case 18:skip(in,4);break;
                case 15:skip(in,3);break;
                default:throw new IOException("Unknown constant-pool tag");
            }
        }
        int poolEnd=pos(bytes,in);skip(in,2);int owner=in.readUnsignedShort();skip(in,2);skip(in,in.readUnsignedShort()*2);
        int fields=in.readUnsignedShort();for(int i=0;i<fields;i++){skip(in,6);attributes(in);}
        int methodsStart=pos(bytes,in),methods=in.readUnsignedShort(),start=-1,name=-1,desc=-1,access=0;
        for(int i=0;i<methods;i++){
            int offset=pos(bytes,in),flags=in.readUnsignedShort(),n=in.readUnsignedShort(),d=in.readUnsignedShort();
            if(method.equals(utf[n])&&descriptor.equals(utf[d])&&(flags&0x508)==0){if(start>=0)throw new IOException("Duplicate hook target");start=offset;name=n;desc=d;access=flags;}
            attributes(in);
        }
        int methodsEnd=pos(bytes,in);if(start<0)throw new IOException("Missing hook target "+method);
        int originalName=count,bridgeName=count+1,bridgeClass=count+2,callbackName=count+3,callbackDesc=count+4,callbackType=count+5,callbackRef=count+6,originalType=count+7,originalRef=count+8,codeName=count+9;
        ByteArrayOutputStream data=new ByteArrayOutputStream(bytes.length+256);DataOutputStream out=new DataOutputStream(data);
        out.write(bytes,0,8);out.writeShort(count+10);out.write(bytes,10,poolEnd-10);
        out.writeByte(1);out.writeUTF("zleOriginal"+method);
        out.writeByte(1);out.writeUTF("zle/Bridge");out.writeByte(7);out.writeShort(bridgeName);
        out.writeByte(1);out.writeUTF(callback);out.writeByte(1);out.writeUTF("(Ljava/lang/Object;)V");
        out.writeByte(12);out.writeShort(callbackName);out.writeShort(callbackDesc);out.writeByte(10);out.writeShort(bridgeClass);out.writeShort(callbackType);
        out.writeByte(12);out.writeShort(originalName);out.writeShort(desc);out.writeByte(10);out.writeShort(owner);out.writeShort(originalType);
        out.writeByte(1);out.writeUTF("Code");
        out.write(bytes,poolEnd,methodsStart-poolEnd);out.writeShort(methods+1);
        out.write(bytes,methodsStart+2,start+2-(methodsStart+2));out.writeShort(originalName);out.write(bytes,start+4,methodsEnd-start-4);
        out.writeShort(access);out.writeShort(name);out.writeShort(desc);out.writeShort(1);out.writeShort(codeName);
        int codeLength=1+3+loadArgs.length+3+1;
        out.writeInt(12+codeLength);out.writeShort(stack);out.writeShort(locals);out.writeInt(codeLength);
        if(!after){out.writeByte(callback.equals("bindDeathSave")?0x2b:0x2a);out.writeByte(0xb8);out.writeShort(callbackRef);}
        out.write(loadArgs);out.writeByte(0xb7);out.writeShort(originalRef);
        if(after){out.writeByte(0x2a);out.writeByte(0xb8);out.writeShort(callbackRef);}
        out.writeByte(returnOpcode);
        out.writeShort(0);out.writeShort(0);out.write(bytes,methodsEnd,bytes.length-methodsEnd);return data.toByteArray();
    }
    static byte[] lockDatabase(byte[] original)throws IOException{
        byte[] bytes=original.clone();
        DataInputStream in=new DataInputStream(new ByteArrayInputStream(bytes));
        if(in.readInt()!=0xCAFEBABE)throw new IOException("Invalid class");
        skip(in,4);int count=in.readUnsignedShort();String[] utf=new String[count];
        for(int i=1;i<count;i++){
            int tag=in.readUnsignedByte();
            switch(tag){
                case 1:utf[i]=in.readUTF();break;
                case 3:case 4:skip(in,4);break;
                case 5:case 6:skip(in,8);i++;break;
                case 7:case 8:case 16:case 19:case 20:skip(in,2);break;
                case 9:case 10:case 11:case 12:case 17:case 18:skip(in,4);break;
                case 15:skip(in,3);break;
                default:throw new IOException("Unknown constant-pool tag "+tag);
            }
        }
        skip(in,6);skip(in,in.readUnsignedShort()*2);
        int fields=in.readUnsignedShort();for(int i=0;i<fields;i++){skip(in,6);attributes(in);}
        int methods=in.readUnsignedShort(),writes=0,loads=0,process=0;
        Set<String> guarded=Set.of("process","serverUpdateNetworkCharacter","serverLoadNetworkCharacter","serverConvertNetworkCharacter","getNetworkUserSteamID","close");
        for(int i=0;i<methods;i++){
            int offset=pos(bytes,in),flags=in.readUnsignedShort();String name=utf[in.readUnsignedShort()];in.readUnsignedShort();
            if(guarded.contains(name)&&(flags&8)==0){
                int updated=flags|0x20;bytes[offset]=(byte)(updated>>8);bytes[offset+1]=(byte)updated;
                if(name.equals("process"))process++;
                if(name.equals("serverLoadNetworkCharacter"))loads++;
                if(name.equals("serverUpdateNetworkCharacter"))writes++;
            }
            attributes(in);
        }
        if(process!=1||loads!=1||writes!=2)throw new IOException("Unexpected database methods");
        return bytes;
    }
    static byte[] patch(byte[] bytes)throws IOException{return patchCommand(bytes,false);}
    static byte[] patchCommand(byte[] bytes,boolean chat)throws IOException{
        String target=chat?"handleServerCommand":"rcon",original=chat?"zleOriginalServerCommand":"zleOriginalRcon";
        String descriptor=chat?"(Ljava/lang/String;Lzombie/core/raknet/UdpConnection;)Ljava/lang/String;":"(Ljava/lang/String;)Ljava/lang/String;";
        DataInputStream in=new DataInputStream(new ByteArrayInputStream(bytes));
        if(in.readInt()!=0xCAFEBABE)throw new IOException("Invalid class");
        in.readUnsignedShort();in.readUnsignedShort();
        int poolCount=in.readUnsignedShort();
        if(poolCount>65527)throw new IOException("Constant pool full");
        String[] utf=new String[poolCount];
        for(int i=1;i<poolCount;i++){
            int tag=in.readUnsignedByte();
            switch(tag){
                case 1:utf[i]=in.readUTF();break;
                case 3:case 4:skip(in,4);break;
                case 5:case 6:skip(in,8);i++;break;
                case 7:case 8:case 16:case 19:case 20:skip(in,2);break;
                case 9:case 10:case 11:case 12:case 17:case 18:skip(in,4);break;
                case 15:skip(in,3);break;
                default:throw new IOException("Unknown constant-pool tag "+tag);
            }
        }
        int poolEnd=pos(bytes,in);
        skip(in,6);int interfaces=in.readUnsignedShort();skip(in,interfaces*2);
        int fields=in.readUnsignedShort();
        for(int i=0;i<fields;i++){skip(in,6);attributes(in);}
        int methodsStart=pos(bytes,in);int methods=in.readUnsignedShort();
        int methodStart=-1,methodName=-1,methodDesc=-1,access=0;
        for(int i=0;i<methods;i++){
            int start=pos(bytes,in),flags=in.readUnsignedShort(),name=in.readUnsignedShort(),desc=in.readUnsignedShort();
            if(original.equals(utf[name]))throw new IOException("Already patched");
            if(target.equals(utf[name])&&descriptor.equals(utf[desc])&&(flags&8)!=0){
                if(methodStart>=0)throw new IOException("Duplicate method");
                methodStart=start;methodName=name;methodDesc=desc;access=flags;
            }
            attributes(in);
        }
        int methodsEnd=pos(bytes,in);
        if(methodStart<0)throw new IOException("Unsupported RCON signature");
        ByteArrayOutputStream data=new ByteArrayOutputStream(bytes.length+256);DataOutputStream out=new DataOutputStream(data);
        out.write(bytes,0,8);out.writeShort(poolCount+(chat?8:7));out.write(bytes,10,poolEnd-10);
        int originalName=poolCount,bridgeName=poolCount+1,bridgeClass=poolCount+2,dispatchName=poolCount+3,nameType=poolCount+4,methodRef=poolCount+5,codeName=poolCount+6;
        out.writeByte(1);out.writeUTF(original);
        out.writeByte(1);out.writeUTF("zle/Bridge");
        out.writeByte(7);out.writeShort(bridgeName);
        out.writeByte(1);out.writeUTF(chat?"dispatchChat":"dispatch");
        out.writeByte(12);out.writeShort(dispatchName);out.writeShort(chat?poolCount+7:methodDesc);
        out.writeByte(10);out.writeShort(bridgeClass);out.writeShort(nameType);
        out.writeByte(1);out.writeUTF("Code");
        if(chat){out.writeByte(1);out.writeUTF("(Ljava/lang/String;Ljava/lang/Object;)Ljava/lang/String;");}
        out.write(bytes,poolEnd,methodsStart-poolEnd);out.writeShort(methods+1);
        int nameOffset=methodStart+2;
        out.write(bytes,methodsStart+2,nameOffset-(methodsStart+2));
        out.writeShort(originalName);out.write(bytes,nameOffset+2,methodsEnd-nameOffset-2);
        out.writeShort(access);out.writeShort(methodName);out.writeShort(methodDesc);out.writeShort(1);
        out.writeShort(codeName);out.writeInt(chat?18:17);
        out.writeShort(chat?2:1);out.writeShort(chat?2:1);out.writeInt(chat?6:5);
        out.writeByte(0x2a);if(chat)out.writeByte(0x2b);out.writeByte(0xb8);out.writeShort(methodRef);out.writeByte(0xb0);
        out.writeShort(0);out.writeShort(0);
        out.write(bytes,methodsEnd,bytes.length-methodsEnd);
        return data.toByteArray();
    }
}




using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Windows.Forms;
internal static class UpdateWorker {
    static string Decode(string s){return Encoding.UTF8.GetString(Convert.FromBase64String(s));}
    [STAThread] static int Main(string[] args){
        string stage=null,backup=null,target=null;
        try{
            if(args.Length!=3)throw new ArgumentException("Update parameters missing");
            int parent=int.Parse(args[0]);target=Decode(args[1]);stage=Decode(args[2]);
            try{using(var process=Process.GetProcessById(parent)){if(!process.WaitForExit(30000))throw new IOException("Der Editor wurde nicht beendet.");}}catch(ArgumentException){}
            backup=target+".previous-"+Guid.NewGuid().ToString("N")+".exe";
            File.Replace(stage,target,backup,true);
            try{
                Process.Start(new ProcessStartInfo(target){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(target)});
            }catch{
                File.Replace(backup,target,null,true);
                Process.Start(new ProcessStartInfo(target){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(target)});
                throw;
            }
            try{File.Delete(backup);}catch{}
            return 0;
        }catch(Exception e){
            MessageBox.Show("Das Update konnte nicht installiert werden. "+e.Message,"Zomboid Live Editor",MessageBoxButtons.OK,MessageBoxIcon.Error);
            return 1;
        }finally{if(stage!=null){try{if(File.Exists(stage))File.Delete(stage);}catch{}}}
    }
}


using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Windows.Forms;
using System.Security.Cryptography;
using System.Linq;
using System.Text.RegularExpressions;
internal static class UpdateWorker {
    static string Decode(string s){return Encoding.UTF8.GetString(Convert.FromBase64String(s));}
    [STAThread] static int Main(string[] args){
        string stage=null,backup=null,target=null;
        try{
            if(args.Length!=4)throw new ArgumentException("Update parameters missing");
            int parent=int.Parse(args[0]);target=Path.GetFullPath(Decode(args[1]));string candidate=Path.GetFullPath(Decode(args[2]));
            if(!target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||!candidate.StartsWith(target+".update-",StringComparison.OrdinalIgnoreCase)||!Regex.IsMatch(candidate.Substring(target.Length+8),@"^[a-fA-F0-9]{32}$")||!Regex.IsMatch(args[3],@"^[a-fA-F0-9]{64}$"))throw new ArgumentException("Ungültige Update-Datei.");
            stage=candidate;
            try{using(var process=Process.GetProcessById(parent)){if(!process.WaitForExit(30000))throw new IOException("Der Editor wurde nicht beendet.");}}catch(ArgumentException){}
            backup=target+".previous-"+Guid.NewGuid().ToString("N")+".exe";
            using(var input=File.OpenRead(stage))using(var sha=SHA256.Create()){
                string actual=String.Concat(sha.ComputeHash(input).Select(b=>b.ToString("x2")));
                if(!actual.Equals(args[3],StringComparison.OrdinalIgnoreCase))throw new IOException("SHA-256 Prüfung fehlgeschlagen.");
            }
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


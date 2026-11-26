using System;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Runtime.InteropServices;

public class MonthUsage { public long Upload; public long Download; }
public class ClientOptions {
 public string ServerHost="";
 public string SshUser="root";
 public string SshIdentityPath="";
 public string CoreExecutable=@"C:\ProgramData\SG-REALITY\sing-box.exe";
}
public class ServerUsage {
 public string Month, CapturedUtc, Timezone, Scope;
 public long UsedBytes, LimitBytes;
}
public class UsageState {
 public string Started = DateTime.UtcNow.ToString("o");
 public string Session = "";
 public long LastUpload, LastDownload;
 public double UploadRate, DownloadRate;
 public bool Connected;
 public string Updated = "";
 public string Error = "";
 public Dictionary<string, MonthUsage> Months = new Dictionary<string, MonthUsage>();
}
public static class VpnApp {
 static ClientOptions options;
 public static ClientOptions Options {
  get {
   if(options==null) {
    string path=Path.Combine(Root,"client.json");
    options=File.Exists(path)?Json().Deserialize<ClientOptions>(File.ReadAllText(path)):new ClientOptions();
   }
   return options;
  }
 }
 public static string ServerHost {get{return Options.ServerHost??"";}}
 static string IdentityPath() {
  string path=Options.SshIdentityPath;
  if(string.IsNullOrWhiteSpace(path))path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".ssh","id_ed25519");
  path=Path.GetFullPath(Environment.ExpandEnvironmentVariables(path));
  if(path.Contains("\""))throw new Exception("SSH key path is invalid");
  return path;
 }
 static void ValidateServerOptions() {
  if(!System.Text.RegularExpressions.Regex.IsMatch(ServerHost,@"^[A-Za-z0-9][A-Za-z0-9.-]*$") || !System.Text.RegularExpressions.Regex.IsMatch(Options.SshUser??"",@"^[A-Za-z_][A-Za-z0-9_-]*$"))throw new Exception("请先在 client.json 配置服务器地址和 SSH 用户。");
 }
 public static string UserSnapshotPath { get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MyVpn","server-usage.json");} }
 public static ServerUsage FetchServerUsage() {
  ValidateServerOptions();
  string ssh=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"System32","OpenSSH","ssh.exe");
  string key=IdentityPath();
  if(!File.Exists(ssh) || !File.Exists(key)) throw new Exception("未找到 OpenSSH 或现有服务器 SSH 密钥。");
  var psi=new ProcessStartInfo(ssh,"-F NUL -o BatchMode=yes -o IdentitiesOnly=yes -o StrictHostKeyChecking=yes -o UpdateHostKeys=no -o ConnectTimeout=10 -o ConnectionAttempts=1 -o ServerAliveInterval=5 -o ServerAliveCountMax=1 -i \""+key+"\" "+Options.SshUser+"@"+ServerHost+" /usr/local/sbin/wg-monthly-quota status") {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
  using(var p=Process.Start(psi)) {
   Task<string> output=p.StandardOutput.ReadToEndAsync(),error=p.StandardError.ReadToEndAsync();
   if(!p.WaitForExit(22000)) {try{p.Kill();}catch{} throw new Exception("服务器查询超时，旧快照已保留。");}
   if(!Task.WaitAll(new Task[]{output,error},3000)) throw new Exception("读取服务器响应超时，旧快照已保留。");
   if(p.ExitCode!=0) {
    string detail=error.Result;
    if(detail.Contains("Permission denied")) throw new Exception("SSH 身份验证失败，请检查现有密钥权限。");
    if(detail.Contains("Host key verification failed") || detail.Contains("REMOTE HOST IDENTIFICATION HAS CHANGED")) throw new Exception("服务器主机密钥校验失败，已停止查询。");
    throw new Exception("无法读取服务器流量，请检查网络或 SSH 连接；旧快照已保留。");
   }
   return ParseServerUsage(output.Result);
  }
 }
 public static ServerUsage ParseServerUsage(string json) {
  var data=Json().Deserialize<Dictionary<string,object>>(json);
  var snapshot=new ServerUsage {Month=Convert.ToString(data["month"]),UsedBytes=Convert.ToInt64(data["used_bytes"]),LimitBytes=Convert.ToInt64(data["limit_bytes"]),CapturedUtc=DateTime.UtcNow.ToString("o"),Timezone=Convert.ToString(data["timezone"]),Scope="服务器 eth0 出站流量"};
  if(snapshot.Month!=Month(DateTime.UtcNow) || snapshot.UsedBytes<0 || snapshot.LimitBytes<=0 || snapshot.Timezone!="Asia/Shanghai") throw new Exception("服务器统计格式或月份异常，旧快照已保留。");
  return snapshot;
 }
 public static void SaveServerUsage(ServerUsage snapshot) {
  string path=UserSnapshotPath; Directory.CreateDirectory(Path.GetDirectoryName(path));
  string temp=path+".tmp-"+Guid.NewGuid().ToString("N");
  try {
   File.WriteAllText(temp,Json().Serialize(snapshot),new System.Text.UTF8Encoding(false));
   if(File.Exists(path)) File.Replace(temp,path,path+".bak"); else File.Move(temp,path);
  } finally {if(File.Exists(temp)) File.Delete(temp);}
 }
 public static ServerUsage ReadServerUsage(string month) {
  ServerUsage latest=null;
  foreach(string path in new[]{Path.Combine(Root,"server-usage.json"),UserSnapshotPath}) {
   try {
    if(!File.Exists(path)) continue;
    var candidate=Json().Deserialize<ServerUsage>(File.ReadAllText(path));
    if(candidate.Month!=month || candidate.UsedBytes<0 || candidate.LimitBytes<=0) continue;
    if(latest==null || DateTime.Parse(candidate.CapturedUtc).ToUniversalTime()>DateTime.Parse(latest.CapturedUtc).ToUniversalTime()) latest=candidate;
   } catch {}
  }
  return latest;
 }
 public static string MeasureLatency() {
  ValidateServerOptions();
  string ssh=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"System32","OpenSSH","ssh.exe");
  string key=IdentityPath();
  if(!File.Exists(ssh) || !File.Exists(key)) throw new Exception("未找到 OpenSSH 或现有服务器密钥。");
  var psi=new ProcessStartInfo(ssh,"-F NUL -T -o BatchMode=yes -o IdentitiesOnly=yes -o StrictHostKeyChecking=yes -o UpdateHostKeys=no -o ConnectTimeout=10 -o ConnectionAttempts=1 -o ServerAliveInterval=5 -o ServerAliveCountMax=1 -i \""+key+"\" "+Options.SshUser+"@"+ServerHost+" \"printf 'MYVPN_READY\\n'; exec cat\"") {UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
  var samples=new List<double>();
  using(var p=Process.Start(psi)) {
   var errors=p.StandardError.ReadToEndAsync();
   try {
    var ready=p.StandardOutput.ReadLineAsync();
    if(!ready.Wait(22000) || ready.Result!="MYVPN_READY") throw new Exception("服务器测试连接或认证失败，未开始计时。");
    // Warm up once; all measured payloads then reuse this authenticated SSH stream.
    for(int i=0;i<6;i++) {
     string payload="MYVPN_RTT_"+Guid.NewGuid().ToString("N");
     var watch=Stopwatch.StartNew();
     p.StandardInput.WriteLine(payload);p.StandardInput.Flush();
     var reply=p.StandardOutput.ReadLineAsync();
     if(!reply.Wait(4000)) throw new Exception("服务器数据回显超时，测试已结束。");
     watch.Stop();
     if(reply.Result!=payload) throw new Exception("服务器回显校验失败，未采用该结果。");
     if(i>0) samples.Add(watch.Elapsed.TotalMilliseconds);
     if(i<5) Thread.Sleep(200);
    }
   } finally {
    try {p.StandardInput.Close();if(!p.WaitForExit(1500))p.Kill();}catch{}
    try {errors.Wait(1000);}catch{}
   }
  }
  double sum=0,min=double.MaxValue,max=0;
  foreach(double value in samples) {sum+=value;min=Math.Min(min,value);max=Math.Max(max,value);}
  return "RTT 平均 "+(sum/samples.Count).ToString("0.0")+" ms · 最低 "+min.ToString("0.0")+" / 最高 "+max.ToString("0.0")+" ms（5 次）";
 }
 [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint threadId);
 [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
 [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool GetUserObjectInformation(IntPtr handle,int index,System.Text.StringBuilder value,int length,out int needed);
 static string DesktopName() {
  var name=new System.Text.StringBuilder(256); int needed;
  if(!GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()),2,name,name.Capacity*2,out needed)) throw new System.ComponentModel.Win32Exception();
  return name.ToString().Replace('\\','_');
 }
 public static string Root = @"C:\ProgramData\SG-VPN-App";
 public static string StatePath { get { return Path.Combine(Root,"usage.json"); } }
 static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 16777216 }; }
 public static string Month(DateTime utc) { return TimeZoneInfo.ConvertTimeFromUtc(utc,TimeZoneInfo.FindSystemTimeZoneById("China Standard Time")).ToString("yyyy-MM"); }
 public static UsageState Load() {
  if (!File.Exists(StatePath)) return new UsageState();
  try { return Json().Deserialize<UsageState>(File.ReadAllText(StatePath)); }
  catch { return Json().Deserialize<UsageState>(File.ReadAllText(StatePath+".bak")); }
 }
 public static void Save(UsageState s) {
  var temp=StatePath+".tmp";
  using(var f=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None)) {
   var bytes=System.Text.Encoding.UTF8.GetBytes(Json().Serialize(s)); f.Write(bytes,0,bytes.Length); f.Flush(true);
  }
  if(File.Exists(StatePath)) File.Replace(temp,StatePath,StatePath+".bak"); else File.Move(temp,StatePath);
 }
 public static void Accumulate(UsageState s,string session,long up,long down,DateTime now) {
  long du=(session==s.Session && up>=s.LastUpload)?up-s.LastUpload:up;
  long dd=(session==s.Session && down>=s.LastDownload)?down-s.LastDownload:down;
  string month=Month(now);
  if(!s.Months.ContainsKey(month)) s.Months[month]=new MonthUsage();
  s.Months[month].Upload+=Math.Max(0,du); s.Months[month].Download+=Math.Max(0,dd);
  DateTime old; double elapsed=DateTime.TryParse(s.Updated,null,System.Globalization.DateTimeStyles.RoundtripKind,out old)?Math.Max(.1,(now-old.ToUniversalTime()).TotalSeconds):1;
  bool continuous=s.Connected && session==s.Session;
  s.UploadRate=continuous?du/elapsed:0; s.DownloadRate=continuous?dd/elapsed:0;
  s.Session=session; s.LastUpload=up; s.LastDownload=down; s.Connected=true; s.Error=""; s.Updated=now.ToString("o");
 }
 public static void Sample() {
  var acl=new MutexSecurity();
  acl.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null),MutexRights.FullControl,AccessControlType.Allow));
  acl.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null),MutexRights.FullControl,AccessControlType.Allow));
  bool created;
  using(var mutex=new Mutex(false,@"Global\SG-VPN-App-Stats",out created,acl)) {
   bool held=false;
   try {
    try { held=mutex.WaitOne(5000); } catch(AbandonedMutexException) { held=true; }
    if(!held) return;
    var s=Load();
    try {
     var settings=Json().Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(Root,"settings.json")));
     var request=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:17909/connections");
     request.Proxy=null; request.Timeout=1800; request.ReadWriteTimeout=1800;
     request.Headers["Authorization"]="Bearer "+(string)settings["secret"];
     string body;
     using(var response=request.GetResponse()) using(var reader=new StreamReader(response.GetResponseStream())) body=reader.ReadToEnd();
     var data=Json().Deserialize<Dictionary<string,object>>(body);
     string session=null;
     foreach(var p in Process.GetProcessesByName("sing-box")) using(p) {
     if(string.Equals(p.MainModule.FileName,Environment.ExpandEnvironmentVariables(Options.CoreExecutable),StringComparison.OrdinalIgnoreCase)) session=p.Id+":"+p.StartTime.ToUniversalTime().Ticks;
     }
     if(session==null) throw new Exception("未找到 VPN 进程");
     Accumulate(s,session,Convert.ToInt64(data["uploadTotal"]),Convert.ToInt64(data["downloadTotal"]),DateTime.UtcNow);
    } catch(Exception e) {
     s.Connected=false; s.UploadRate=s.DownloadRate=0; s.Updated=DateTime.UtcNow.ToString("o");
     s.Error=Process.GetProcessesByName("sing-box").Length==0?"":"暂时无法读取 VPN 状态："+e.Message;
    }
    Save(s);
   } finally { if(held) mutex.ReleaseMutex(); }
  }
 }
 static int RunTask(string action) {
  var psi=new ProcessStartInfo("schtasks.exe", action+" /TN SG-DirectVPN") { UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true };
  using(var p=Process.Start(psi)) { string output=p.StandardOutput.ReadToEnd()+p.StandardError.ReadToEnd(); p.WaitForExit(); if(p.ExitCode!=0) throw new Exception(output); return p.ExitCode; }
 }
 public static bool ReadStartup() {
  var psi=new ProcessStartInfo("schtasks.exe","/Query /TN SG-VPN-OpenWindow /XML") {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
  using(var p=Process.Start(psi)) {
   var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();
   if(!p.WaitForExit(6000)) {try{p.Kill();}catch{}throw new Exception("读取自启设置超时");}
   Task.WaitAll(new Task[]{output,error});if(p.ExitCode!=0)throw new Exception("无法读取自启设置");
   var xml=new System.Xml.XmlDocument();xml.LoadXml(output.Result);
   var enabled=xml.SelectSingleNode("/*[local-name()='Task']/*[local-name()='Settings']/*[local-name()='Enabled']");
   return enabled==null || !string.Equals(enabled.InnerText,"false",StringComparison.OrdinalIgnoreCase);
  }
 }
 public static void ChangeStartup(bool enabled) {
  var psi=new ProcessStartInfo("schtasks.exe","/Change /TN SG-VPN-OpenWindow "+(enabled?"/ENABLE":"/DISABLE")) {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
  using(var p=Process.Start(psi)) {
   var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();
   if(!p.WaitForExit(6000)) {try{p.Kill();}catch{}throw new Exception("保存自启设置超时");}
   Task.WaitAll(new Task[]{output,error});if(p.ExitCode!=0 || ReadStartup()!=enabled)throw new Exception("无法保存自启设置");
  }
 }
 static void Control(bool connect) {
  if(!connect) Sample();
  RunTask(connect?"/Run":"/End");
  DateTime deadline=DateTime.UtcNow.AddSeconds(35);
  while(DateTime.UtcNow<deadline) {
   Thread.Sleep(800); Sample(); var s=Load();
   if(s.Connected==connect && (connect || Process.GetProcessesByName("sing-box").Length==0)) return;
  }
  throw new Exception(connect?"连接超时，请检查 VPN 日志。":"断开未完成，请检查 VPN 计划任务。");
 }
 public static string Size(double bytes) {
  string[] units={"B","KB","MB","GB","TB"}; int i=0;
  while(bytes>=1024 && i<units.Length-1){bytes/=1024;i++;}
  return bytes.ToString(i==0?"0":"0.00")+" "+units[i];
 }
 static void SelfTest() {
  var s=new UsageState(); DateTime nov=new DateTime(2026,11,25,0,0,0,DateTimeKind.Utc);
  Accumulate(s,"a",100,200,nov); Accumulate(s,"a",150,250,nov.AddSeconds(1));
  if(s.Months["2026-11"].Upload!=150) throw new Exception("double count");
  Accumulate(s,"b",10,20,nov.AddSeconds(2));
  if(s.Months["2026-11"].Download!=270) throw new Exception("restart");
  Accumulate(s,"b",30,50,new DateTime(2026,11,30,16,0,1,DateTimeKind.Utc));
  if(s.Months["2026-12"].Download!=30) throw new Exception("month rollover");
  var restored=Json().Deserialize<UsageState>(Json().Serialize(s));
  Accumulate(restored,"b",30,50,new DateTime(2026,11,30,16,0,2,DateTimeKind.Utc));
  if(restored.Months["2026-12"].Download!=30) throw new Exception("persistence");
  string valid=Json().Serialize(new Dictionary<string,object>{{"month",Month(DateTime.UtcNow)},{"timezone","Asia/Shanghai"},{"used_bytes",12345L},{"limit_bytes",500000000000L}});
  if(ParseServerUsage(valid).UsedBytes!=12345) throw new Exception("server parsing");
  bool rejected=false;try {ParseServerUsage(valid.Replace("12345","-1"));} catch {rejected=true;}
  if(!rejected) throw new Exception("negative server counter accepted");
  File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"selftest-result.txt"),"PASS: cumulative counters, restart, month rollover, persistence, server parsing and invalid counter rejection");
 }
 [STAThread] public static int Main(string[] args) {
  try {
   if(args.Length>0 && args[0]=="--selftest") { SelfTest(); return 0; }
   if(args.Length>0 && args[0]=="--startup-selftest") {
    bool original=ReadStartup();
    try {ChangeStartup(!original);if(ReadStartup()==original)throw new Exception("Startup toggle failed");}
    finally {ChangeStartup(original);}
    File.WriteAllText(args[1],"PASS: startup toggle and original state restored ("+original+")");return 0;
   }
   if(args.Length>0 && args[0]=="--query-selftest") {
    var snapshot=FetchServerUsage();
    File.WriteAllText(args[1],Json().Serialize(snapshot)+Environment.NewLine+MeasureLatency());return 0;
   }
   if(args.Length>0 && args[0]=="--ui-selftest") {
    Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
    using(var window=new MainWindow()) {window.TestRestore();window.Close();}
    File.WriteAllText(args[1],"PASS: minimized window restores, taskbar entry remains visible"); return 0;
   }
   if(args.Length>0 && args[0]=="--layout-selftest") {
    Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
    using(var window=new MainWindow()){window.TestResponsiveLayout();window.Close();}
    File.WriteAllText(args[1],"PASS: minimum, normal and large window layouts; right alignment, footer anchoring, non-overlap");return 0;
   }
   if(args.Length>0 && args[0]=="--preview") {
    Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
    using(var window=new MainWindow()) {
     window.Show(); Application.DoEvents();
     using(var bitmap=new Bitmap(window.Width,window.Height)) {
      window.DrawToBitmap(bitmap,new Rectangle(0,0,bitmap.Width,bitmap.Height)); bitmap.Save(args[1],System.Drawing.Imaging.ImageFormat.Png);
     }
     window.Close();
    }
    return 0;
   }
   if(args.Length>0 && args[0]=="--collector") {
    bool created; using(var singleton=new Mutex(true,@"Global\SG-VPN-App-Collector",out created)) {
     if(!created) return 0;
     while(true) { try { Sample(); } catch(Exception e) { File.WriteAllText(Path.Combine(Root,"collector-error.txt"),DateTime.UtcNow.ToString("o")+" "+e.Message); } Thread.Sleep(1000); }
    }
   }
   if(args.Length>0 && (args[0]=="--connect" || args[0]=="--disconnect")) { Control(args[0]=="--connect"); return 0; }
   if(args.Length>0 && (args[0]=="--startup-on" || args[0]=="--startup-off")) {ChangeStartup(args[0]=="--startup-on");return 0;}
   Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
   string windowKey=@"Local\SG-VPN-App-ShowWindow-v4-"+DesktopName()+"-"+WindowsIdentity.GetCurrent().User.Value;
   bool unique; using(var showEvent=new EventWaitHandle(false,EventResetMode.AutoReset,windowKey,out unique)) {
    if(!unique) { showEvent.Set(); return 0; }
    Application.Run(new MainWindow(showEvent));
   }
   return 0;
  } catch(Exception e) {
   if(args.Length>1 && args[0]=="--layout-selftest") {File.WriteAllText(args[1],"FAILED: "+e.ToString());return 1;}
   if(args.Length>0 && (args[0]=="--connect" || args[0]=="--disconnect" || args[0].StartsWith("--startup-"))) {
    try { File.AppendAllText(Path.Combine(Root,"control-error.log"),DateTime.UtcNow.ToString("o")+" "+args[0]+" "+e.ToString()+Environment.NewLine); } catch {}
   } else MessageBox.Show(e.Message,"我的vpn",MessageBoxButtons.OK,MessageBoxIcon.Error);
   return 1;
  }
 }
}
public class MainWindow:Form {
 [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr handle,int command);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);
 Label status,upload,download,rates,downloadRate,note,queryResult,latencyResult;
 Button toggle,refreshUsage,settingsButton;
 bool connected,busy,latencyBusy;
 bool fittingHeader;
 bool centeringContent;
 TableLayoutPanel contentGrid;
 Font fittedHeaderFont;
 NotifyIcon tray;
 System.Windows.Forms.Timer timer;
 System.Windows.Forms.Timer activationTimer;
 EventWaitHandle showEvent;
 Color ink=Color.FromArgb(235,240,247), muted=Color.FromArgb(150,162,181), green=Color.FromArgb(154,177,212);
 ToolTip details=new ToolTip {AutoPopDelay=12000,InitialDelay=500,ReshowDelay=100};
 Label TextAt(string text,int x,int y,int width,int height,float size,Color color) {
  var l=new Label {Text=text,Location=new Point(x,y),Size=new Size(width,height),ForeColor=color,Font=new Font("Microsoft YaHei UI",size),BackColor=Color.Transparent}; Controls.Add(l); return l;
 }
 public MainWindow(EventWaitHandle activation=null) {
  showEvent=activation;
  Text="我的vpn"; ClientSize=new Size(344,340); BackColor=Color.FromArgb(22,28,39); ForeColor=ink;
  FormBorderStyle=FormBorderStyle.Sizable; MaximizeBox=true; MinimumSize=new Size(360,340); StartPosition=FormStartPosition.CenterScreen; AutoScaleMode=AutoScaleMode.Dpi;
  using(var stream=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("MyVpn.Icon")) Icon=(Icon)new Icon(stream,32,32).Clone();
  rates=TextAt("↑ 0 B/s",34,28,156,36,13,ink);
  downloadRate=TextAt("↓ 0 B/s",207,28,156,36,13,ink);
  latencyResult=TextAt("—",380,28,156,36,13,muted);
  rates.TextAlign=downloadRate.TextAlign=latencyResult.TextAlign=ContentAlignment.MiddleLeft;latencyResult.Cursor=Cursors.Hand;
  latencyResult.Click+=async(o,e)=>await QueryLatency();
  upload=TextAt("本机上传  —",34,92,242,30,10,ink);
  download=TextAt("本机下载  —",294,92,242,30,10,ink);
  status=TextAt("正在读取状态…",34,300,242,36,11,green);status.TextAlign=ContentAlignment.MiddleLeft;
  toggle=new Button {Text="请稍候",Location=new Point(294,300),Size=new Size(124,36),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(86,110,151),ForeColor=ink,Font=new Font("Microsoft YaHei UI",11)};
  toggle.FlatAppearance.BorderSize=0; toggle.Click+=async (o,e)=>await Toggle(); Controls.Add(toggle);
  note=TextAt("",34,155,502,24,9,muted);
  refreshUsage=new Button {Text="刷新用量",Location=new Point(34,200),Size=new Size(124,36),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(35,45,61),ForeColor=ink,Font=new Font("Microsoft YaHei UI",10)};
  settingsButton=new Button {Text="设置",Location=new Point(294,200),Size=new Size(124,36),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(35,45,61),ForeColor=ink,Font=new Font("Microsoft YaHei UI",10)};
  refreshUsage.FlatAppearance.BorderColor=Color.FromArgb(68,84,107);settingsButton.FlatAppearance.BorderColor=Color.FromArgb(68,84,107);
  toggle.FlatAppearance.MouseOverBackColor=Color.FromArgb(102,127,167);toggle.FlatAppearance.MouseDownBackColor=Color.FromArgb(72,94,131);
  refreshUsage.Click+=async(o,e)=>await QueryUsage();settingsButton.Click+=(o,e)=>ShowSettings();Controls.Add(refreshUsage);Controls.Add(settingsButton);
  queryResult=TextAt("",34,250,502,24,9,muted);
  details.SetToolTip(note,"已使用量为服务器整机月度出站快照；按北京时间每月重置。");
  details.SetToolTip(upload,"本机从启用统计起记录的上传量，与服务器出站快照独立。");
  details.SetToolTip(download,"本机从启用统计起记录的下载量，与服务器出站快照独立。");
  details.SetToolTip(latencyResult,"点击测试到服务器的数据往返延迟；5 次回显，不含建连和认证。");
  details.SetToolTip(refreshUsage,"读取服务器最新月度出站计数；查询失败时保留旧快照。");
  BuildResponsiveLayout();
  tray=new NotifyIcon {Icon=Icon,Text="我的vpn",Visible=true};
  var menu=new ContextMenuStrip(); menu.Items.Add("打开我的vpn",null,(o,e)=>RestoreWindow());
  menu.Items.Add("退出界面（保持 VPN 状态）",null,(o,e)=>Close()); tray.ContextMenuStrip=menu;
  tray.DoubleClick+=(o,e)=>RestoreWindow();
  tray.MouseClick+=(o,e)=>{if(e.Button==MouseButtons.Left) RestoreWindow();};
  activationTimer=new System.Windows.Forms.Timer {Interval=150};
  activationTimer.Tick+=(o,e)=>{if(showEvent!=null && showEvent.WaitOne(0)) RestoreWindow();}; activationTimer.Start();
  Shown+=(o,e)=>RestoreWindow();
  FormClosed+=(o,e)=>{timer.Stop();activationTimer.Stop();tray.Dispose();details.Dispose();if(fittedHeaderFont!=null)fittedHeaderFont.Dispose();};
  timer=new System.Windows.Forms.Timer {Interval=1500}; timer.Tick+=(o,e)=>RefreshState(); timer.Start(); RefreshState();
 }
 void BuildResponsiveLayout() {
  Controls.Clear();
  var root=new TableLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(24),ColumnCount=2,RowCount=7,Margin=Padding.Empty};
  contentGrid=root;
  root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
  root.RowStyles.Add(new RowStyle(SizeType.Absolute,48));root.RowStyles.Add(new RowStyle(SizeType.Absolute,40));
  root.RowStyles.Add(new RowStyle(SizeType.AutoSize));root.RowStyles.Add(new RowStyle(SizeType.AutoSize));root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
  root.RowStyles.Add(new RowStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.Absolute,40));
  var top=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
  top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
  top.RowStyles.Add(new RowStyle(SizeType.Percent,100));
  foreach(var label in new[]{rates,downloadRate,latencyResult}) {label.Dock=DockStyle.Fill;label.Margin=Padding.Empty;}
  rates.TextAlign=downloadRate.TextAlign=latencyResult.TextAlign=ContentAlignment.MiddleLeft;
  latencyResult.AutoSize=true;latencyResult.Margin=new Padding(16,0,0,0);
  var speedGroup=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,FlowDirection=FlowDirection.LeftToRight,WrapContents=false,Margin=Padding.Empty,Padding=new Padding(0,10,0,0)};
  rates.Dock=downloadRate.Dock=DockStyle.None;rates.AutoSize=downloadRate.AutoSize=true;
  rates.Margin=new Padding(0,0,8,0);downloadRate.Margin=Padding.Empty;
  speedGroup.Controls.Add(rates);speedGroup.Controls.Add(downloadRate);
  top.Controls.Add(speedGroup,0,0);top.Controls.Add(latencyResult,1,0);
  root.Controls.Add(top,0,0);root.SetColumnSpan(top,2);
  foreach(var label in new[]{upload,download}) {label.Dock=DockStyle.Fill;label.AutoSize=true;label.Margin=Padding.Empty;}
  upload.TextAlign=ContentAlignment.MiddleLeft;download.TextAlign=ContentAlignment.MiddleRight;download.Margin=new Padding(16,0,0,0);
  root.Controls.Add(upload,0,1);root.Controls.Add(download,1,1);
  note.AutoSize=true;note.Dock=DockStyle.Fill;note.Margin=new Padding(0,10,0,14);
  root.Controls.Add(note,0,2);root.SetColumnSpan(note,2);
  AddButtonCell(root,refreshUsage,0,3,false);AddButtonCell(root,settingsButton,1,3,true);
  queryResult.AutoSize=true;queryResult.Dock=DockStyle.Fill;queryResult.Margin=new Padding(0,6,0,4);
  queryResult.Visible=!string.IsNullOrEmpty(queryResult.Text);queryResult.TextChanged+=(o,e)=>queryResult.Visible=!string.IsNullOrEmpty(queryResult.Text);
  root.Controls.Add(queryResult,0,4);root.SetColumnSpan(queryResult,2);
  status.Dock=DockStyle.Fill;status.AutoSize=true;status.Margin=Padding.Empty;status.TextAlign=ContentAlignment.MiddleLeft;
  root.Controls.Add(status,0,6);AddButtonCell(root,toggle,1,6,true);
  var host=new Panel {Dock=DockStyle.Fill,Margin=Padding.Empty};
  root.Dock=DockStyle.None;host.Controls.Add(root);Controls.Add(host);
  Action center=()=>{
   if(centeringContent || host.ClientSize.Width<=0)return;centeringContent=true;
   try {
    int left=Math.Max(TextRenderer.MeasureText(upload.Text,upload.Font).Width,Math.Max(refreshUsage.GetPreferredSize(Size.Empty).Width,TextRenderer.MeasureText(status.Text,status.Font).Width));
    int right=Math.Max(TextRenderer.MeasureText(download.Text,download.Font).Width,Math.Max(settingsButton.GetPreferredSize(Size.Empty).Width,toggle.GetPreferredSize(Size.Empty).Width));
    int summary=TextRenderer.MeasureText(note.Text,note.Font).Width;
    int width=Math.Min(host.ClientSize.Width,Math.Max(332,Math.Max(left+16+right,summary)+48));
    root.SetBounds((host.ClientSize.Width-width)/2,0,width,host.ClientSize.Height);
   } finally {centeringContent=false;}
  };
  host.SizeChanged+=(o,e)=>center();
  foreach(var label in new[]{upload,download,status,note})label.TextChanged+=(o,e)=>center();
  toggle.TextChanged+=(o,e)=>center();center();
  top.SizeChanged+=(o,e)=>FitHeaderWidth(top.ClientSize.Width);
  rates.TextChanged+=(o,e)=>FitHeaderWidth(top.ClientSize.Width);
  downloadRate.TextChanged+=(o,e)=>FitHeaderWidth(top.ClientSize.Width);
  latencyResult.TextChanged+=(o,e)=>FitHeaderWidth(top.ClientSize.Width);
  FitHeaderWidth(top.ClientSize.Width);
 }
 void FitHeaderWidth(int available) {
  if(fittingHeader || available<=0)return;fittingHeader=true;
  try {
   float size=13;
   while(size>9) {
    using(var font=new Font("Microsoft YaHei UI",size)) {
     int needed=TextRenderer.MeasureText(rates.Text,font).Width+TextRenderer.MeasureText(downloadRate.Text,font).Width+TextRenderer.MeasureText(latencyResult.Text,font).Width+24;
     if(needed<=available)break;
    }
    size-=.5f;
   }
   if(fittedHeaderFont!=null && Math.Abs(fittedHeaderFont.Size-size)<.1)return;
   var previous=fittedHeaderFont;fittedHeaderFont=new Font("Microsoft YaHei UI",size);
   rates.Font=downloadRate.Font=latencyResult.Font=fittedHeaderFont;
   if(previous!=null)previous.Dispose();
  } finally {fittingHeader=false;}
 }
 void AddButtonCell(TableLayoutPanel root,Button button,int column,int row,bool right) {
  var cell=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,WrapContents=false,FlowDirection=right?FlowDirection.RightToLeft:FlowDirection.LeftToRight,Margin=right?new Padding(16,0,0,0):Padding.Empty,Padding=Padding.Empty};
  button.AutoSize=true;button.AutoSizeMode=AutoSizeMode.GrowAndShrink;button.MinimumSize=new Size(100,36);button.Padding=new Padding(14,3,14,3);button.Margin=Padding.Empty;
  cell.Controls.Add(button);root.Controls.Add(cell,column,row);
 }
 Rectangle ClientBounds(Control control) {
  return new Rectangle(PointToClient(control.Parent.PointToScreen(control.Location)),control.Size);
 }
 public void TestResponsiveLayout() {
  Show();Application.DoEvents();
  foreach(var size in new[]{new Size(344,301),new Size(344,340),new Size(900,600)}) {
   ClientSize=size;PerformLayout();Application.DoEvents();
   var footer=ClientBounds(toggle);var actions=ClientBounds(settingsButton);var speed=ClientBounds(rates);var down=ClientBounds(downloadRate);var delay=ClientBounds(latencyResult);
   var content=ClientBounds(contentGrid);
   if(Math.Abs(content.Left-(ClientSize.Width-content.Right))>1)throw new Exception("Unequal outer whitespace");
   if(Math.Abs(actions.Right-footer.Right)>2 || Math.Abs(footer.Right-(content.Right-24))>2)throw new Exception("Right edge alignment failed: settings="+actions+", footer="+footer+", content="+content);
   if(delay.Left-down.Right>24)throw new Exception("Excessive gap before latency");
   if(Math.Abs(footer.Bottom-(ClientSize.Height-28))>4)throw new Exception("Footer did not follow window height");
   if(speed.IntersectsWith(down) || down.IntersectsWith(delay) || ClientBounds(upload).IntersectsWith(ClientBounds(download)))throw new Exception("Columns overlap");
   foreach(var control in new Control[]{rates,downloadRate,latencyResult,upload,download,note,refreshUsage,settingsButton,status,toggle}) {
    var bounds=ClientBounds(control);if(bounds.Left<0 || bounds.Right>ClientSize.Width || bounds.Top<0 || bounds.Bottom>ClientSize.Height)throw new Exception("Control outside window");
   }
  }
 }
 void RestoreWindow() {
  bool minimized=WindowState==FormWindowState.Minimized;
  ShowInTaskbar=true; Show();if(minimized)WindowState=FormWindowState.Normal;
  bool onScreen=false;
  foreach(var screen in Screen.AllScreens) if(screen.WorkingArea.IntersectsWith(Bounds)) onScreen=true;
  if(!onScreen) CenterToScreen();
  ShowWindowAsync(Handle,minimized?9:5);
  BringToFront(); TopMost=true; TopMost=false; Activate();
  SetForegroundWindow(Handle);
 }
 public void TestRestore() {
  Show(); Application.DoEvents(); WindowState=FormWindowState.Minimized; Application.DoEvents();
  RestoreWindow(); Application.DoEvents();
  if(!Visible || !ShowInTaskbar || WindowState!=FormWindowState.Normal) throw new Exception("Window restore failed");
 }
 void RefreshState() {
  try {
   var s=VpnApp.Load(); DateTime updated;
   bool fresh=DateTime.TryParse(s.Updated,null,System.Globalization.DateTimeStyles.RoundtripKind,out updated) && (DateTime.UtcNow-updated.ToUniversalTime()).TotalSeconds<12;
   connected=s.Connected&&fresh;
   if(!busy) {status.Text=!fresh?"●  状态暂不可用":connected?"●  已连接":"○  已断开"; status.ForeColor=connected?green:muted; toggle.Text=connected?"断开 VPN":"连接 VPN";toggle.Enabled=fresh;}
   string month=VpnApp.Month(DateTime.UtcNow); MonthUsage usage;
   if(!s.Months.TryGetValue(month,out usage)) usage=new MonthUsage();
   upload.Text="本机上传  "+VpnApp.Size(usage.Upload); download.Text="本机下载  "+VpnApp.Size(usage.Download);
   rates.Text="↑ "+VpnApp.Size(connected?s.UploadRate:0)+"/s";
   downloadRate.Text="↓ "+VpnApp.Size(connected?s.DownloadRate:0)+"/s";
   DateTime started=DateTime.Parse(s.Started).ToLocalTime();
   note.Text="已使用 "+VpnApp.Size(usage.Upload+usage.Download)+" · 本机累计 · 始于 "+started.ToString("MM-dd HH:mm");
   {
    try {
     var server=VpnApp.ReadServerUsage(month);
     if(server!=null) {
      var captured=DateTime.Parse(server.CapturedUtc,null,System.Globalization.DateTimeStyles.RoundtripKind).ToLocalTime();
      note.Text="已使用 "+(server.UsedBytes/1e9).ToString("0.00")+" GB · 额度 "+(server.LimitBytes/1e9).ToString("0.##")+" GB · 更新 "+captured.ToString("MM-dd HH:mm");
     }
    } catch { note.Text="当前显示本机用量"; }
   }
   if(!string.IsNullOrEmpty(s.Error)) note.Text=s.Error;
  } catch(Exception e) {status.Text="统计读取失败";note.Text=e.Message;toggle.Enabled=false;}
 }
 async Task QueryUsage() {
  refreshUsage.Enabled=false;refreshUsage.Text="刷新中…";queryResult.Text="正在查询…";
  try {
   var snapshot=await Task.Run(()=>{var value=VpnApp.FetchServerUsage();VpnApp.SaveServerUsage(value);return value;});
   if(IsDisposed) return;
   RefreshState();queryResult.ForeColor=green;queryResult.Text="已更新 · "+DateTime.Now.ToString("HH:mm:ss");
  } catch(Exception e) {if(!IsDisposed) {queryResult.ForeColor=Color.Salmon;queryResult.Text=e.Message;}}
  finally {if(!IsDisposed) {refreshUsage.Enabled=true;refreshUsage.Text="刷新用量";}}
 }
 async Task QueryLatency() {
  if(latencyBusy)return;latencyBusy=true;latencyResult.Text="…";latencyResult.Cursor=Cursors.WaitCursor;
  try {
   string result=await Task.Run(()=>VpnApp.MeasureLatency());
   if(!IsDisposed) {
    var value=System.Text.RegularExpressions.Regex.Match(result,@"RTT 平均 ([0-9.,]+) ms");
    latencyResult.Text=value.Success?value.Groups[1].Value+" ms":"—";
    details.SetToolTip(latencyResult,result);latencyResult.ForeColor=muted;
   }
  } catch(Exception e) {if(!IsDisposed) {latencyResult.Text="—";details.SetToolTip(latencyResult,e.Message);}}
  finally {latencyBusy=false;if(!IsDisposed)latencyResult.Cursor=Cursors.Hand;}
 }
 async Task Toggle() {
  if(busy) return; busy=true; bool target=!connected; toggle.Enabled=false; toggle.Text=target?"正在连接…":"正在断开…";
  try {
   int code=await Task.Run(()=>{
    var psi=new ProcessStartInfo(Application.ExecutablePath,target?"--connect":"--disconnect") {UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden};
    using(var p=Process.Start(psi)) {p.WaitForExit();return p.ExitCode;}
   });
   if(code!=0) MessageBox.Show("操作未完成，请查看系统提示。","我的vpn");
  } catch(System.ComponentModel.Win32Exception e) { if(e.NativeErrorCode!=1223) MessageBox.Show(e.Message,"我的vpn"); }
  finally {busy=false;RefreshState();}
 }
 void ShowSettings() {
  using(var settings=new Form {Text="设置",ClientSize=new Size(430,220),BackColor=BackColor,ForeColor=ink,Icon=Icon,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}) {
   var startup=new CheckBox {Text="开机自启",AutoCheck=false,Enabled=false,Location=new Point(28,28),Size=new Size(250,32),Font=new Font("Microsoft YaHei UI",12),ForeColor=ink};
   var feedback=new Label {Text="读取中…",Location=new Point(28,72),Size=new Size(375,26),ForeColor=muted,Font=new Font("Microsoft YaHei UI",9)};
   var history=new Button {Text="每月记录",Location=new Point(28,125),Size=new Size(136,38),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(35,45,61),ForeColor=ink,Font=new Font("Microsoft YaHei UI",10)};
   history.FlatAppearance.BorderColor=Color.FromArgb(68,84,107);history.Click+=(o,e)=>ShowHistory(settings);
   settings.Controls.Add(startup);settings.Controls.Add(feedback);settings.Controls.Add(history);
   details.SetToolTip(startup,"登录 Windows 后自动打开应用。");
   settings.Shown+=async(o,e)=>{
    try {bool value=await Task.Run(()=>VpnApp.ReadStartup());if(!settings.IsDisposed){startup.Checked=value;startup.Enabled=true;feedback.Text="";}}
    catch(Exception ex){if(!settings.IsDisposed)feedback.Text=ex.Message;}
   };
   startup.Click+=async(o,e)=>{
    bool target=!startup.Checked;startup.Enabled=false;feedback.Text="正在保存…";
    try {
     int code=await Task.Run(()=>{
      using(var process=Process.Start(new ProcessStartInfo(Application.ExecutablePath,target?"--startup-on":"--startup-off") {UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden})) {process.WaitForExit();return process.ExitCode;}
     });
     bool actual=await Task.Run(()=>VpnApp.ReadStartup());
     if(!settings.IsDisposed){startup.Checked=actual;feedback.Text=code==0&&actual==target?"已保存":"未能保存，请重试";}
    } catch(System.ComponentModel.Win32Exception ex){if(!settings.IsDisposed)feedback.Text=ex.NativeErrorCode==1223?"已取消":ex.Message;}
    catch(Exception ex){if(!settings.IsDisposed)feedback.Text=ex.Message;}
    finally{if(!settings.IsDisposed)startup.Enabled=true;}
   };
   settings.ShowDialog(this);
  }
 }
 void ShowHistory(Form owner=null) {
  try {
   var s=VpnApp.Load();var f=new Form {Text="本机每月流量记录",ClientSize=new Size(500,340),StartPosition=FormStartPosition.CenterParent};
   var list=new ListView {Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true}; list.Columns.Add("月份",110);list.Columns.Add("上传",120);list.Columns.Add("下载",120);list.Columns.Add("总计",130);
   var keys=new List<string>(s.Months.Keys);keys.Sort();keys.Reverse();
   foreach(var key in keys) {var u=s.Months[key];list.Items.Add(new ListViewItem(new[]{key,VpnApp.Size(u.Upload),VpnApp.Size(u.Download),VpnApp.Size(u.Upload+u.Download)}));}
   f.Controls.Add(list);f.ShowDialog(owner??this);f.Dispose();
  } catch(Exception e) {MessageBox.Show(e.Message);}
 }
}

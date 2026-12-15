using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Runtime.InteropServices;
using System.Threading.Tasks; using System.Windows; using System.Windows.Controls; using System.Windows.Interop;
namespace GhostDrivers {
static class Test {
  [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int m,IntPtr w,IntPtr l);
  static int bad; static void Check(string n,bool ok){ Console.WriteLine((ok?"ok   ":"FAIL ")+n); if(!ok) bad++; }
  static GhostDevice G(string id,string cls){ var g=new GhostDevice(); g.InstanceId=id; g.Name="N "+id; g.ClassName=cls; return g; }
  static ScanResult R(params string[] ids){ var r=new ScanResult(); foreach(var i in ids) r.Ghosts.Add(G(i,i.StartsWith("a")?"Net":"USB"));
    var p=new OemPackage(); p.InfName="oem1.inf"; p.Version="1"; r.Candidates.Add(p); return r; }
  static T F<T>(string n) where T:class { return (T)typeof(App).GetField(n,BindingFlags.NonPublic|BindingFlags.Static).GetValue(null); }
  [STAThread] static int Main(){
    var ix=typeof(AppLinker).GetMethod("IndexInfFiles",BindingFlags.NonPublic|BindingFlags.Static); var sw0=System.Diagnostics.Stopwatch.StartNew();
    var now=(List<string>)ix.Invoke(null,new object[]{new ScanReporter(false)}); long tn=sw0.ElapsedMilliseconds; sw0.Restart();
    var was=OldIndex(); Console.WriteLine("     inf search "+tn+" ms (was "+sw0.ElapsedMilliseconds+" ms), files "+now.Count+" / "+was.Count);
    Check("same inf files as before",new HashSet<string>(now,StringComparer.OrdinalIgnoreCase).SetEquals(was));
    Loc.Use("ko",null); var e=new List<string>(); var m=new MainModel();
    m.Load(R("a1","a2","b1"),e,e);
    m.AllDevices.First(d=>d.InstanceId=="a1").IsChecked=true; m.Drivers[0].IsChecked=true;
    m.AllDevices.First(d=>d.InstanceId=="a2").SetStatus("Failed","why"); m.Groups.First(g=>g.ClassName=="USB").IsExpanded=false;
    var same=m.AllDevices[0]; m.Reload(R("b1","a2","a1"),e,e,true); Check("unchanged result leaves rows alone",ReferenceEquals(same,m.AllDevices[0]));
    m.Reload(R("a1","a2","b1","b2"),e,e,true);
    Func<string> rows=()=>string.Join(" ",m.DeviceRows.Select(x=>x is GroupItem?"["+((GroupItem)x).ClassName+"]":((DeviceItem)x).InstanceId+(((DeviceItem)x).IsFirst?"^":"")+(((DeviceItem)x).IsLast?"_":"")));
    var usb=m.Groups.First(g=>g.ClassName=="USB"); string shut=rows(); usb.IsExpanded=true; string open=rows(); m.ApplyFilter("b2"); string one=rows(); m.ApplyFilter(""); string back=rows(); usb.IsExpanded=false;
    Check("device rows follow collapse and search: "+open+" | "+one,shut.Contains("[USB]")&&!shut.Contains("b1")&&open.Contains("[USB] b1^ b2_")&&open.Contains("[Net] a1^ a2_")&&one=="[USB] b2^_"&&back==open&&rows()==shut);
    Check("new ghost appears, unchecked",m.DeviceCount==4 && !m.AllDevices.First(d=>d.InstanceId=="b2").IsChecked);
    Check("check kept",m.AllDevices.First(d=>d.InstanceId=="a1").IsChecked && m.SelectedDeviceCount==1 && m.Drivers[0].IsChecked);
    Check("failure reason kept",m.AllDevices.First(d=>d.InstanceId=="a2").StatusText=="why");
    Check("collapsed group kept",!m.Groups.First(g=>g.ClassName=="USB").IsExpanded);
    m.Reload(R("a2"),e,e,false); Check("reconnected device leaves; manual rescan clears failure",m.DeviceCount==1 && m.AllDevices[0].CanEdit);
    m.AllDevices[0].SetStatus("Removed","x"); m.DropRemoved(); m.Reload(R("a2"),e,e,true); Check("rebuilds after a removal",m.DeviceCount==1);
    Func<string,bool,NetworkName> NW=(n,on)=>new NetworkName{Id=Guid.NewGuid(),Name=n,IsConnected=on};
    var c1=Networks.Choose(new List<NetworkName>{NW("네트워크",false),NW("네트워크 2",true)});
    Check("network 2 takes the old name, old record goes",c1.Count==2&&c1[0].NewName=="네트워크"&&c1[0].Blockers.Single()==c1[1].Id&&c1[1].NewName==null&&!c1[1].IsConnected);
    var c2=Networks.Choose(new List<NetworkName>{NW("Network",true),NW("Network 2",true)}); Check("two connected: nothing to do",c2.Count==0);
    var c3=Networks.Choose(new List<NetworkName>{NW("Network",true),NW("Network 5",true),NW("Network 2",false)}); Check("5 becomes 2",c3[0].NewName=="Network 2"&&c3[0].Blockers.Count==1&&c3.Count==2&&c3.All(x=>x.Name!="Network"));
    Check("plain names left alone",Networks.Choose(new List<NetworkName>{NW("Office",false),NW("Lab 1",true),NW("Home",true)}).Count==0);
    Func<string,CommandLine> CL=x=>CommandLine.Parse(x.Split(' '));
    Check("cli ok",CL("/report a.txt").IsValid&&CL("/report a.txt").ReportPath=="a.txt"&&CL("/remove all /backup").RemoveDrivers&&CL("/REMOVE devices /olderthan 365").OlderThanDays==365);
    Check("cli rejects",!CL("/remove").IsValid&&!CL("/remove everything").IsValid&&!CL("/remove drivers /olderthan 9").IsValid&&!CL("/remove devices /olderthan x").IsValid&&!CL("/restorepoint").IsValid&&!CL("remove all").IsValid&&!CL("/remove devices /olderthn 9").IsValid);
    var r9=R("a1","a2","b1"); r9.Ghosts[0].LastSeen=DateTime.Now.AddDays(-400); r9.Ghosts[1].LastSeen=DateTime.Now.AddDays(-10); r9.Candidates[0].Size=3L<<30; r9.Networks=c1; r9.ComPorts.Add(7); r9.Filters.Add(new FilterEntry{ClassKey="{x}",ClassName="CDROM",ValueName="UpperFilters",Service="GEARAspiWDM"});
    m.Load(r9,e,e); Check("nothing preselected",m.SelectedDeviceCount+m.SelectedDriverCount+m.SelectedRenumberCount==0);
    Check("numbers counted",m.RenumberCount==2&&m.TraceCount==2&&m.HomeFreeText.Contains("3.0 GB"));
    m.SelectOldDevices(); Check("older than a year: only the known old one",m.SelectedDeviceCount==1&&m.AllDevices.First(d=>d.InstanceId=="a1").IsChecked);
    m.Networks[0].IsChecked=true; m.Reload(r9,e,e,false); Check("network check kept",m.Networks[0].IsChecked&&m.SelectedRenumberCount==1);
    m.FilterItems[0].IsChecked=true; m.ActiveTab=MainModel.TracesTab; m.Reload(r9,e,e,false); Check("filter check kept; tab counts its own",m.SelectedTraceCount==1&&m.PendingTraceCount==1&&m.CanRemove&&m.SelectedRenumberCount==1);
    Check("software devices: Wi-Fi Direct waits for a restart, ROOT and SWD aren't renumbered",!Renumber.ComesBackOnRescan(@"{5d624f94-8850-40c3-a3fa-a4fd2080baf3}\VWIFIMP_WFD\5&1")&&Renumber.ComesBackAfterRestart(@"{5d624f94-8850-40c3-a3fa-a4fd2080baf3}\VWIFIMP_WFD\5&1")&&!Renumber.ComesBackOnRescan(@"ROOT\NET\0001")&&!Renumber.ComesBackAfterRestart(@"ROOT\NET\0001")&&!Renumber.ComesBackOnRescan(@"SWD\MMDEVAPI\X")&&!Renumber.ComesBackAfterRestart(@"SWD\MMDEVAPI\X")&&Renumber.ComesBackOnRescan(@"PCI\VEN_8086&DEV_2723\4&1")&&Renumber.ComesBackOnRescan(@"USB\VID_0BDA&PID_8153\1"));
    m.ActiveTab=MainModel.RenumberTab; Check("renumber tab ignores traces",m.PendingTraceCount==0&&m.PendingRenumberCount==1);
    m.SelectOldDevices(); m.SetAllDevices(true); m.SetAllDrivers(true); Check("select all leaves filters",m.SelectedTraceCount==1); m.SetAllDevices(false); m.SetAllDrivers(false);
    string win=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    Check("driver paths",Filters.DriverPath(null,"a")==win+@"\System32\drivers\a.sys"&&Filters.DriverPath(@"\SystemRoot\System32\drivers\b.sys","a")==win+@"\System32\drivers\b.sys"&&Filters.DriverPath(@"system32\DRIVERS\c.sys","a")==win+@"\system32\DRIVERS\c.sys"&&Filters.DriverPath(@"\??\C:\x\d.sys","a")==@"C:\x\d.sys"&&Filters.DriverPath(@"%SystemRoot%\e.sys","a")==win+@"\e.sys"&&Filters.DriverPath(@"\\srv\x.sys","a")==null&&Filters.DriverPath(@"C:\a.exe -k","a")==null);
    Check("other filters keep order",string.Join(",",Filters.Without(new[]{"A","gearaspiwdm","B"},"GEARAspiWDM"))=="A,B");
    Check("reg backup",Filters.RegFile(new FilterEntry{ClassKey="{k}",ValueName="UpperFilters"},new[]{"A"}).EndsWith("\\{k}]\r\n\"UpperFilters\"=hex(7):41,00,00,00,00,00\r\n"));
    using(var hk=Microsoft.Win32.Registry.LocalMachine){ var br=typeof(Filters).GetMethod("IsBroken",BindingFlags.NonPublic|BindingFlags.Static); Func<string,bool> B=x=>(bool)br.Invoke(null,new object[]{hk,x});
      Check("missing service is broken, real ones are not",B("GEARAspiWDM_none")&&!B("partmgr")&&!B("disk")&&!B("HidUsb")&&!B("usbccgp")&&!B("")); }
    Check("healthy PC: no filters listed",Filters.Find(new ScanReporter(false)).Count==0);
    Check("cli picks old only",CL("/remove devices /olderthan 365").ChooseDevices(m).Count==1&&CL("/remove drivers").ChooseDevices(m).Count==0&&CL("/remove all").ChooseDevices(m).Count==3);
    var rep=Report.Build(m); Console.WriteLine(rep); Check("report hides private data",!rep.Contains("네트워크 2")&&!rep.Contains(Environment.MachineName)&&rep.Contains("COM7"));
    var z=DeviceScanner.Scan(null,false); Console.WriteLine("     real: networks "+string.Join(", ",z.Networks.Select(x=>x.Name+"->"+x.NewName))+" | com "+string.Join(",",z.ComPorts)+" | free "+z.Candidates.Sum(x=>x.Size));
    Check("com database read",((List<int>)typeof(ComPorts).GetMethod("Reserved",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null)).Count>0);
    Check("connected network found",((System.Collections.IList)typeof(Networks).GetMethod("ConnectedNetworks",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null)).Count>0);
    var app=typeof(App); int rc=0;
    var t=new System.Windows.Threading.DispatcherTimer(); t.Interval=TimeSpan.FromMilliseconds(100); 
    t.Tick+=async (s,a)=>{ t.Stop(); try { await Drive(); } catch(Exception x){ Check(x.ToString(),false);} finally { F<Window>("window").Close(); } };
    t.Start(); app.GetMethod("Main",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{new string[0]});
    Console.WriteLine(bad==0?"ALL OK":bad+" FAILED"); return rc+bad; }
  static List<string> OldIndex(){ var r=new List<string>(); var pend=new Stack<string>(); var roots=(IEnumerable<string>)typeof(AppLinker).GetMethod("ProgramRoots",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
    foreach(var x in roots) pend.Push(x);
    while(pend.Count>0){ var f=pend.Pop(); try{ r.AddRange(System.IO.Directory.GetFiles(f,"*.inf").Where(z=>z.EndsWith(".inf",StringComparison.OrdinalIgnoreCase))); foreach(var c in System.IO.Directory.GetDirectories(f)) if((System.IO.File.GetAttributes(c)&System.IO.FileAttributes.ReparsePoint)==0) pend.Push(c);}catch{} } return r; }
  // 가짜 깃허브를 이 PC 에 열어 놓고 업데이트를 끝까지 해 봄
  static byte[] Build(string version){ string p=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fake.dll"); var o=new System.CodeDom.Compiler.CompilerParameters{OutputAssembly=p};
    new Microsoft.CSharp.CSharpCodeProvider().CompileAssemblyFromSource(o,"[assembly: System.Reflection.AssemblyVersion(\""+version+"\")]"); return System.IO.File.ReadAllBytes(p); }
  static async Task UpdateTest(Window w,MainModel m){
    var rsa=new System.Security.Cryptography.RSACryptoServiceProvider(2048); rsa.PersistKeyInCsp=false;
    string realSite=Updater.Site, realKey=Updater.PublicKey, realPath=Updater.AppPath; var realRestart=App.restart;
    string exe=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"installed.exe"); int restarts=0; string tag="v9.9.9"; byte[] program=Build("9.9.9.0"), sig=null; bool online=true;
    Action reset=()=>{ System.IO.File.Delete(exe+".old"); System.IO.File.WriteAllText(exe,"old"); sig=rsa.SignData(program,"SHA256"); m.Update=UpdateState.None; };
    Func<bool> untouched=()=>System.IO.File.ReadAllText(exe)=="old"&&!System.IO.File.Exists(exe+".new")&&!System.IO.File.Exists(exe+".old");
    int port; var probe=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0); probe.Start(); port=((System.Net.IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
    var web=new System.Net.HttpListener(); web.Prefixes.Add("http://localhost:"+port+"/"); web.Start();
    var serve=Task.Run(()=>{ try{ while(true){ var c=web.GetContext(); string u=c.Request.Url.AbsolutePath; byte[] body=null;
      if(!online) c.Response.StatusCode=404; else if(u.EndsWith("/latest")){ c.Response.StatusCode=302; c.Response.RedirectLocation="http://localhost:"+port+"/releases/tag/"+tag; }
      else if(u.EndsWith("/v9.9.9/GhostDrivers.exe.sig")) body=sig; else if(u.EndsWith("/v9.9.9/GhostDrivers.exe")) body=program; else c.Response.StatusCode=404;
      if(body!=null){ c.Response.ContentLength64=body.Length; c.Response.OutputStream.Write(body,0,body.Length); } c.Response.Close(); } }catch{} });
    Func<Task> check=()=>(Task)typeof(App).GetMethod("CheckUpdate",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
    Func<Task> press=async ()=>{ Click(w,"UpdateButton"); await Until(()=>m.Update==UpdateState.Failed||restarts>0,20000); };
    var button=(Button)w.FindName("UpdateButton");
    try{
      Updater.Site="http://localhost:"+port; Updater.AppPath=exe; App.restart=()=>{ restarts++; m.Update=UpdateState.None; };
      reset(); Updater.PublicKey=""; await check(); Check("no key: no update check",m.Update==UpdateState.None&&!button.IsVisible);
      Updater.PublicKey=rsa.ToXmlString(false);
      Action manager=()=>typeof(App).GetMethod("ShowUpdateManager",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
      Updater.AppPath=@"C:\Users\a\AppData\Local\Microsoft\WinGet\Packages\donghyunlim86.GhostDrivers_Microsoft.Winget.Source_8wekyb3d8bbwe\GhostDrivers.exe"; tag="v9.9.9"; manager(); await check();
      Check("winget install: no update check, no check button, says winget",Updater.Manager=="winget"&&m.Update==UpdateState.None&&((FrameworkElement)w.FindName("CheckUpdateButton")).Visibility==Visibility.Collapsed&&m.AppVersion.Contains("winget"));
      Updater.AppPath=@"C:\Users\a\scoop\apps\ghostdrivers\current\GhostDrivers.exe"; string scoop=Updater.Manager; Updater.AppPath=@"D:\Tools\GhostDrivers.exe"; string plain=Updater.Manager;
      Check("Scoop found, a plain folder is not a package",scoop=="Scoop"&&plain==null);
      Updater.AppPath=exe; manager(); Check("plain install: check button back",((FrameworkElement)w.FindName("CheckUpdateButton")).Visibility==Visibility.Visible&&!m.AppVersion.Contains("winget"));
      tag="v1.0.0"; await check(); Check("older release ignored",m.Update==UpdateState.None);
      tag="v"+Report.Build(m).Split('\n')[0].Trim().Split(' ')[2]; await check(); Check("same release ignored: "+tag,m.Update==UpdateState.None);
      tag="v9.9.9-beta"; await check(); Check("odd tag ignored",m.Update==UpdateState.None);
      online=false; await check(); Check("offline is quiet",m.Update==UpdateState.None); online=true; tag="v9.9.9";
      m.CheckUpdates=false; await check(); Check("switched off: no button, saved",m.Update==UpdateState.None&&System.IO.File.ReadAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"GhostDrivers.ini")).Contains("CheckUpdates=false"));
      m.CheckUpdates=true; await Until(()=>m.Update==UpdateState.Ready,10000); await Task.Delay(50); Check("switched on: button with the version",m.Update==UpdateState.Ready&&button.IsVisible&&m.UpdateNote=="9.9.9");
      Func<Task> checkNow=async ()=>{ Click(w,"CheckUpdateButton"); await Until(()=>((Button)w.FindName("CheckUpdateButton")).IsEnabled,10000); };
      m.CheckUpdates=false; m.Update=UpdateState.None; await checkNow(); Check("check button works with automatic off",m.Update==UpdateState.Ready&&m.CheckNote==null);
      m.Update=UpdateState.None; tag="v1.0.0"; await checkNow(); Check("check button: up to date",m.Update==UpdateState.None&&m.AppVersion.EndsWith(Loc.T("UpToDate")));
      online=false; await checkNow(); Check("check button: offline",m.Update==UpdateState.None&&m.AppVersion.EndsWith(Loc.T("CheckFailed"))); online=true; tag="v9.9.9"; m.CheckNote=null;
      m.CheckUpdates=true; await Until(()=>m.Update==UpdateState.Ready,10000);
      sig[5]^=1; await press(); Check("wrong signature refused",m.Update==UpdateState.Failed&&untouched()&&m.UpdateError==Loc.T("UpdateForged"));
      reset(); await check(); program[program.Length-1]^=1; await press(); Check("changed program refused",m.Update==UpdateState.Failed&&untouched());
      var other=new System.Security.Cryptography.RSACryptoServiceProvider(2048); other.PersistKeyInCsp=false; reset(); await check(); sig=other.SignData(program,"SHA256"); await press(); Check("someone else's signature refused",m.Update==UpdateState.Failed&&untouched());
      program=Build("9.9.8.0"); reset(); await check(); await press(); Check("properly signed older version refused",m.Update==UpdateState.Failed&&untouched());
      program=Build("9.9.9.0"); reset(); await check(); online=false; await press(); Check("download fails: old version stays",m.Update==UpdateState.Failed&&untouched()&&m.UpdateError!=null); online=true;
      App.restart=()=>{ throw new Exception("no"); }; await press(); Check("cannot start: old version comes back",m.Update==UpdateState.Failed&&untouched());
      App.restart=()=>{ restarts++; }; m.IsBusy=true; Click(w,"UpdateButton"); await Task.Delay(2000); Check("waits while removing",restarts==0&&untouched()&&m.Update==UpdateState.Downloading); m.IsBusy=false;
      await Until(()=>restarts>0,10000); Check("updated",restarts==1&&System.IO.File.ReadAllBytes(exe).SequenceEqual(program)&&System.IO.File.ReadAllText(exe+".old")=="old"&&!System.IO.File.Exists(exe+".new"));
      Updater.CleanUp(); Check("old version cleaned up",!System.IO.File.Exists(exe+".old"));
      m.UpdateDetail="9.9.9"; m.Update=UpdateState.Done; await Task.Delay(50); Check("updated badge shows",button.IsVisible&&m.UpdateText==Loc.T("Updated")); Click(w,"UpdateButton"); await Task.Delay(50); Check("and goes away",!button.IsVisible);
    } finally { web.Close(); App.restart=realRestart; Updater.Site=realSite; Updater.PublicKey=realKey; Updater.AppPath=realPath; m.Update=UpdateState.None; System.IO.File.Delete(exe); }
  }
  static void Click(Window w,string n){ ((Button)w.FindName(n)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
  static async Task Until(Func<bool> f,int ms){ var sw=System.Diagnostics.Stopwatch.StartNew(); while(!f()&&sw.ElapsedMilliseconds<ms) await Task.Delay(30); }
  static async Task Drive(){
    var w=F<Window>("window"); w.Left=-5000; var m=F<MainModel>("model"); var h=new WindowInteropHelper(w).Handle;
    Check("tabs closed before scan",!((RadioButton)w.FindName("NavDevices")).IsEnabled);
    var sf=typeof(MainModel).GetField("scan",BindingFlags.NonPublic|BindingFlags.Instance); var tot=System.Diagnostics.Stopwatch.StartNew();
    var ms=new long[5]; var names=new HashSet<string>[]{new HashSet<string>(),new HashSet<string>(),new HashSet<string>(),new HashSet<string>(),new HashSet<string>()}; double prev=0; int ps=0; bool back=false, jump=false; string cnt="";
    Click(w,"ScanButton"); Check("scan starts",m.IsScanning); var ghost=(GhostIcon)((Border)w.FindName("StartIcon")).Child; Check("ghost gets busy",ghost.Scanning);
    while(m.IsBusy&&tot.ElapsedMilliseconds<60000){ var p=(ScanProgress)sf.GetValue(m); long t0=tot.ElapsedMilliseconds; await Task.Delay(15); ms[p.Step]+=tot.ElapsedMilliseconds-t0; if(p.Current!=null) names[p.Step].Add(p.Current); if(p.Step==ps&&m.ScanPercent<prev-0.01&&((ScanProgress)sf.GetValue(m)).Step==ps) back=true; prev=((ScanProgress)sf.GetValue(m)).Step==p.Step?m.ScanPercent:0; ps=((ScanProgress)sf.GetValue(m)).Step; if(p.Step==ScanProgress.Drivers&&m.ScanCount!="")cnt=m.ScanCount; }
    Console.WriteLine("     total "+tot.ElapsedMilliseconds+" ms, steps "+string.Join("/",ms)+" ms, names shown "+string.Join("/",names.Select(x=>x.Count))+", drivers "+cnt);
    if(Environment.GetEnvironmentVariable("CI")==null) Check("steps even",ms.Max()-ms.Min()<500); Check("bar never goes back within a step",!back);
    Check("ghost calms down",!ghost.Scanning);
    var cards=m.ScanSteps; Check("cards stay checked and match the counts",cards.All(x=>x.State==ScanStepItem.Done)&&cards.Select(x=>x.Found).SequenceEqual(new[]{m.DeviceCount,m.AppCount,m.DriverCount,m.RenumberCount,m.TraceCount})&&m.HomeTitle==Loc.T("ScanDone"));
    Check("scan ends on Home",m.HasScanned && ((FrameworkElement)w.FindName("HomePage")).IsVisible && m.ScanError==null);
    Console.WriteLine("     counts "+m.DeviceCount+" "+m.AppCount+" "+m.DriverCount+" "+m.RenumberCount);
    string ini=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"GhostDrivers.ini"); Func<string> I=()=>System.IO.File.ReadAllText(ini);
    Action<string,string> Pick=(n,t)=>{ var b=(ComboBox)w.FindName(n); b.SelectedItem=b.Items.Cast<ComboBoxItem>().First(x=>(string)x.Tag==t); };
    Func<string,string> Shown=n=>(string)((ComboBoxItem)((ComboBox)w.FindName(n)).SelectedItem).Content;
    Pick("LanguageBox","de"); Check("language fixed",Loc.Language=="de"&&I().Contains("Language=de")&&Shown("ThemeBox").StartsWith("Automatisch"));
    Pick("LanguageBox","fr"); Check("language changed again",Loc.Language=="fr"&&Shown("LanguageBox")=="Français");
    Pick("LanguageBox",""); Check("language back to automatic",Loc.Language==Loc.FromWindows()&&System.Text.RegularExpressions.Regex.IsMatch(I(),"(?m)^Language=\\r?$")&&Shown("LanguageBox")==Loc.T("Automatic"));
    Check("settings file explains itself in the app language",I().Contains("# "+Loc.T("ScanOnStart")));
    Pick("LanguageBox","ja"); Check("and follows a language change",I().Contains("# シ")||I().Contains("# "+Loc.T("ScanOnStart"))&&Loc.Language=="ja"); Pick("LanguageBox","");
    System.IO.File.AppendAllText(ini,"Mine=1\r\n"); m.ScanOnStart=!m.ScanOnStart; m.ScanOnStart=!m.ScanOnStart; Check("unknown settings kept",I().Contains("Mine=1"));
    var log=new RemovalLog(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"log")); Check("empty log makes no file",!log.Saved); log.Add("Mice","Good mouse","ID1",null); log.Add("Mice","Bad mouse","ID2",App.Reason(5)); log.Result="R"; log.Save();
    var lt=log.Build(); Check("log: failures first, no PC name",log.Saved&&lt.IndexOf("Bad mouse")<lt.IndexOf("Good mouse")&&lt.Contains("(0x5)")&&lt.Contains("[Mice]")&&!lt.Contains(Environment.MachineName));
    bool sys=Fluent.IsDark; Pick("ThemeBox","dark"); bool d1=Fluent.IsDark; Pick("ThemeBox","light"); bool d2=Fluent.IsDark; Pick("ThemeBox",""); Check("theme fixed and released",d1&&!d2&&Fluent.IsDark==sys&&System.Text.RegularExpressions.Regex.IsMatch(I(),"(?m)^Theme=\\r?$"));
    m.RestorePoint=true; m.Backup=true; m.ScanOnStart=true; Pick("OldBox","6"); Check("switches saved",I().Contains("RestorePoint=true")&&I().Contains("Backup=true")&&I().Contains("ScanOnStart=true")&&I().Contains("OldMonths=6")&&m.SelectOldText.Contains("6"));
    StartMenu.Folder=AppDomain.CurrentDomain.BaseDirectory; string lnk=System.IO.Path.Combine(StartMenu.Folder,"Ghost Drivers.lnk"); System.IO.File.Delete(lnk);
    m.InStartMenu=true; bool made=System.IO.File.Exists(lnk)&&StartMenu.IsAdded&&m.InStartMenu; m.InStartMenu=false; Check("start menu shortcut added and removed",made&&!System.IO.File.Exists(lnk)&&!StartMenu.IsAdded);
    m.RestorePoint=false; m.Backup=false; m.ScanOnStart=false; Pick("OldBox","12");
    Check("Bluetooth kept out of Select all without a settings file",F<List<string>>("excludeClass").SequenceEqual(new[]{"Bluetooth"}));
    Click(w,"ExcludeButton"); foreach(CheckBox x in ((Panel)w.FindName("ExcludeList")).Children) x.IsChecked=(string)x.Tag=="Net"; ((TextBox)w.FindName("ExcludeNames")).Text="Citrix,  VMware"; Click(w,"ExcludeSave");
    Check("exclusions saved",I().Contains("ExcludeClass=Net")&&I().Contains("ExcludeName=Citrix,VMware")&&((TextBlock)w.FindName("ExcludedText")).Text.Contains("VMware")&&!((FrameworkElement)w.FindName("ExcludeOverlay")).IsVisible);
    Action load=()=>typeof(App).GetMethod("LoadConfig",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
    load(); Check("settings file replaces the default",F<List<string>>("excludeClass").SequenceEqual(new[]{"Net"})&&F<List<string>>("excludeName").Count==2);
    System.IO.File.WriteAllText(ini,I().Replace("ExcludeClass=Net","ExcludeClass=")); load(); Check("an empty list stays empty",F<List<string>>("excludeClass").Count==0);
    Click(w,"HomeDrivers"); Check("card opens tab",((FrameworkElement)w.FindName("DriversPage")).IsVisible && !((FrameworkElement)w.FindName("HomePage")).IsVisible);
    Func<string,bool> see=x=>((FrameworkElement)w.FindName(x)).IsVisible; typeof(App).GetField("coffeeShown",BindingFlags.NonPublic|BindingFlags.Static).SetValue(null,DateTime.MinValue);
    Action<bool> result=bad=>App.ShowResult(new List<ResultItem>{new ResultItem{Name="A",Note="Mouse"},new ResultItem{Name="B",Note="no",Failed=bad}},"T",null);
    result(true); await Task.Delay(100); Check("result: failures first, no coffee",see("ResultPage")&&!see("ResultCoffeeLine")&&((ResultItem)((ItemsControl)w.FindName("ResultList")).Items[0]).Failed);
    Click(w,"ResultClose"); await Task.Delay(50); Check("result closes to the same tab",!see("ResultPage")&&see("DriversPage"));
    result(false); await Task.Delay(50); Check("coffee line the first time",see("ResultCoffeeLine")&&I().Contains("CoffeeShown="+DateTime.Today.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)));
    load(); result(false); await Task.Delay(50); Check("then not for a month, even after a restart",see("ResultPage")&&!see("ResultCoffeeLine"));
    ((RadioButton)w.FindName("NavDrivers")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Task.Delay(50); Check("pressing the same tab closes the result",!see("ResultPage"));
    result(false); ((RadioButton)w.FindName("NavHome")).IsChecked=true; await Task.Delay(50); Check("another page closes the result",!see("ResultPage")&&see("HomePage")&&ghost.Mood==GhostMood.Driving);
    await UpdateTest(w,m);
    var sw=System.Diagnostics.Stopwatch.StartNew(); Click(w,"DrvRescan"); Check("tab rescan busy, list still usable",m.RescanNote==Loc.T("RescanBusy") && m.IsRefreshing && m.IsIdle && !((Button)w.FindName("DrvRescan")).IsEnabled);
    await Until(()=>!m.IsRefreshing,30000); Console.WriteLine("     quick scan "+sw.ElapsedMilliseconds+" ms");
    await Task.Delay(100); Check("tab rescan says it finished",sw.ElapsedMilliseconds>=1000&&m.RescanMark=="Done"&&m.RescanNote==Loc.T("RescanSame"));
    await Task.Delay(4000); Check("and goes back",m.RescanNote==null&&m.RescanMark==null);
    var rt=typeof(App).GetMethod("RescanText",BindingFlags.NonPublic|BindingFlags.Static); Func<string,string,string> rx=(x,y)=>(string)rt.Invoke(null,new object[]{new HashSet<string>(x.Split(' ')),new HashSet<string>(y.Split(' '))});
    Check("rescan texts",rx("a b","a b c d")==Loc.N("RescanMore",2)&&rx("a b","a")==Loc.N("RescanFewer",1)&&rx("a b","a c")==Loc.T("RescanChanged"));
    sw.Restart(); Click(w,"AppRescan"); await Until(()=>!m.IsRefreshing,30000); Console.WriteLine("     apps scan "+sw.ElapsedMilliseconds+" ms");
    var lf=typeof(MainModel).GetField("loaded",BindingFlags.NonPublic|BindingFlags.Instance);
    lf.SetValue(m,"stale"); for(int i=0;i<5;i++) SendMessage(h,0x219,(IntPtr)7,IntPtr.Zero);
    await Task.Delay(300); Check("waits for quiet",(string)lf.GetValue(m)=="stale");
    await Until(()=>(string)lf.GetValue(m)!="stale",15000); Check("device change reloads list",(string)lf.GetValue(m)!="stale");
    var ov=(FrameworkElement)w.FindName("ConfirmOverlay"); lf.SetValue(m,"stale"); ov.Visibility=Visibility.Visible; SendMessage(h,0x219,(IntPtr)7,IntPtr.Zero);
    await Task.Delay(6000); Check("held while confirm dialog is open",(string)lf.GetValue(m)=="stale");
    Click(w,"ConfirmCancel"); await Until(()=>(string)lf.GetValue(m)!="stale",15000); Check("applied after dialog closes",(string)lf.GetValue(m)!="stale");
    lf.SetValue(m,"stale"); m.IsBusy=true; SendMessage(h,0x219,(IntPtr)7,IntPtr.Zero); await Task.Delay(5000); Check("held while removing",(string)lf.GetValue(m)=="stale"); m.IsBusy=false;
  }
} }

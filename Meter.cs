using System.Runtime.InteropServices;
using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Threading;
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
class Meter:Form {
 class Job {
  public DateTime start,end,last;
 public long input,cache,output;
 public string state="Working";
 public long total {get{return input+output;}}
 public double Cost(double[] r){return ((input-cache)*r[0]+cache*r[1]+output*r[2])/1e6;}
 }
 Dictionary<string,Job> jobs=new Dictionary<string,Job>();
 Dictionary<string,long> offsets=new Dictionary<string,long>();
 HashSet<string> seen=new HashSet<string>();
 readonly string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex","sessions");
 string config=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkydiveMeterPublic","rates.txt");
 double[] rates={2.5,.25,15,0,10,50,30,10};
 double quota=-1; long minutes,reset;
 DateTime stamp;
 bool online,custom,error;
 
 
 static string Field(string s,string name){return Regex.Match(s,"\""+name+"\":\"?([^\",}]+)").Groups[1].Value;}
 static long Num(string s,string key){long n; long.TryParse(Field(s,key),out n);return n;}
 HashSet<string> desktop=new HashSet<string>();
 [DllImport("winsqlite3")]static extern int sqlite3_open_v2(byte[] name,out IntPtr db,int flags,IntPtr vfs);
 [DllImport("winsqlite3")]static extern int sqlite3_close(IntPtr db);
 [DllImport("winsqlite3",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int n,out IntPtr stmt,IntPtr tail);
 [DllImport("winsqlite3")]static extern int sqlite3_step(IntPtr stmt);
 [DllImport("winsqlite3")]static extern int sqlite3_finalize(IntPtr stmt);
 [DllImport("winsqlite3")]static extern IntPtr sqlite3_column_text16(IntPtr stmt,int i);
 [DllImport("winsqlite3")]static extern double sqlite3_column_double(IntPtr stmt,int i);
 int tasks,running;double elapsed,latest;string status;
 bool gpt;
 double week,lastSeconds;bool synced;
 class Span {public double a,b;}
 static double Union(List<Span> rows,double cutoff){
 double right=cutoff,total=0;
 foreach(var p in rows.OrderBy(x=>x.a)){
 total+=Math.Max(0,p.b-Math.Max(right,p.a));right=Math.Max(right,p.b);}
 return total;}
 double Percent(double sec){return sec/(Hours*36);}
 double Credits(double sec){return sec*rates[5]/60;}
 double Value(double sec){return rates[3]>0?sec*rates[3]/60:Credits(sec)*rates[7]/1000;}
 double Tokens(double sec){return Math.Round(sec*rates[6]);}
 string Pct(double sec){return Percent(sec).ToString("0.####")+"%";}
 
 [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Devices {void List(int flow,int flags,out Collection c);}
 [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Collection {void Count(out int count);void Item(int n,out Device d);}
 [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Device {void Activate(ref Guid iid,int context,IntPtr args,out Manager m);}
 [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Manager {void A();void B();void List(out Sessions s);}
 [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Sessions {void Count(out int n);void Item(int n,[MarshalAs(UnmanagedType.IUnknown)]out object session);}
 [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Control2 {void State(out int s);void A();void B();void C();void D();void E();void F();void G();void H();void I();void J();void PID(out int id);}
 static void Release(object o){if(o!=null)Marshal.ReleaseComObject(o);}
 HashSet<int> skyIds=new HashSet<int>();
 int inspected;
 bool? Probe(){
 Devices dev=null;Collection list=null;bool failed=false;inspected=0;
 try{
 dev=(Devices)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
 dev.List(1,1,out list);int n;list.Count(out n);
 for(int i=0;i<n;i++){
 Device d=null;Manager m=null;Sessions ss=null;
 try{
 list.Item(i,out d);Guid id=typeof(Manager).GUID;d.Activate(ref id,5,IntPtr.Zero,out m);
 m.List(out ss);int count;ss.Count(out count);
 for(int k=0;k<count;k++){
 object raw=null;
 try{ss.Item(k,out raw);var ctl=(Control2)raw;int state,pid;ctl.State(out state);ctl.PID(out pid);inspected++;
 if(state==1&&skyIds.Contains(pid))return true;}
 finally{Release(raw);}
 }
 }catch{failed=true;}finally{Release(ss);Release(m);Release(d);}
 }
 return failed?(bool?)null:false;
 }catch{return null;}finally{Release(list);Release(dev);}
 }
 List<Span> listening=new List<Span>();
 string logPath {get{return Path.Combine(Path.GetDirectoryName(config),"listening.tsv");}}
 bool manual,saveFailed,loaded,dirty;
 bool? mic;
 double prev,saveAt,extra;
 Span open;
 void Track(double now,bool on){
 if(open!=null&&now>=prev&&now-prev<4){open.b=now;dirty=true;}
 else open=null;
 if(!on)open=null;
 else if(open==null){open=new Span{a=now,b=now};listening.Add(open);}
 prev=now;
 }
 void SaveMic(){
 if(!dirty)return;
 try{
 Directory.CreateDirectory(Path.GetDirectoryName(logPath));
 string tmp=logPath+".tmp";
 File.WriteAllLines(tmp,listening.Where(x=>x.b>x.a).Select(x=>x.a.ToString("R")+"\t"+x.b.ToString("R")));
 if(File.Exists(logPath))File.Replace(tmp,logPath,null);else File.Move(tmp,logPath);
 dirty=saveFailed=false;
 }catch{saveFailed=true;}
 }
 void UpdateMic(double now){
 if(!loaded){
 try{if(File.Exists(logPath))foreach(string line in File.ReadAllLines(logPath)){
 var v=line.Split('\t');double a,b;
 if(v.Length==2&&double.TryParse(v[0],out a)&&double.TryParse(v[1],out b)&&a<b&&b<=now&&b>now-604800)listening.Add(new Span{a=a,b=b});}
 loaded=true;}catch{saveFailed=true;return;}
 }
 if(!online)manual=false;
 mic=online?Probe():(bool?)false;
 bool was=open!=null;
 Track(now,manual||mic==true);
 if(now>=saveAt||was&&open==null){listening.RemoveAll(x=>x.b<now-604800);SaveMic();saveAt=now+10;}
 }

 void Sky(){
 var rows=new List<Span>();week=lastSeconds=0;tasks=running=0;elapsed=latest=0;status="No data";
 try{
 var dir=Path.Combine(Path.GetDirectoryName(home),"skydive","tasks");
 double now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000.0;
 UpdateMic(now);
 long day=new DateTimeOffset(DateTime.Today).ToUnixTimeSeconds();
 try{foreach(var path in Directory.GetFiles(dir,"primary.sqlite3",SearchOption.AllDirectories)){
 IntPtr db=IntPtr.Zero,st=IntPtr.Zero;
 try{
 if(sqlite3_open_v2(System.Text.Encoding.UTF8.GetBytes(path+"\0"),out db,1,IntPtr.Zero)!=0)throw new IOException();
 if(sqlite3_prepare16_v2(db,"SELECT cast(record as text) FROM tasks",-1,out st,IntPtr.Zero)!=0)throw new IOException();
 int rc;status="Idle";
 while((rc=sqlite3_step(st))==100){
 string row=Marshal.PtrToStringUni(sqlite3_column_text16(st,0));
 double start,end,created;
 if(!double.TryParse(Field(row,"created"),out created) )continue;
 if(created>=day)
 tasks++;
 if(!double.TryParse(Field(row,"activated"),out start))continue;
 if(!double.TryParse(Field(row,"deactivated"),out end)){if(!online)continue;end=now;running++;}
 end=Math.Min(end,now);
 if(end<start)continue;
 rows.Add(new Span{a=start,b=end});
 double seconds=end-start;
 if(created>latest)lastSeconds=seconds;
 if(created>latest){latest=created;status=Field(row,"state")=="done"?"Finished":"Inactive";}
 }
 if(rc!=101)throw new IOException();
 }finally{if(st!=IntPtr.Zero)sqlite3_finalize(st);if(db!=IntPtr.Zero)sqlite3_close(db);}
 }
 }catch{status="No data";}
 synced=minutes==10080&&reset>now&&reset<=now+604800;
 activity=rows;double taskTime=Union(rows,day);rows.AddRange(listening);elapsed=Union(rows,day);extra=Math.Max(0,elapsed-taskTime);week=Union(rows,synced?reset-604800:now-604800);
 if(running>0)status="Working";else if(open!=null)status="Listening";else if(status=="No data")status="Mic only";
 }catch{status="No data";}
 }
 string Duration(double seconds){return ((long)seconds/3600).ToString("00")+TimeSpan.FromSeconds(seconds).ToString(@"\:mm\:ss");}
 void SkyPanel(Graphics g){
 using(var b=new SolidBrush(Ink("202C40")))g.FillRectangle(b,10,140,340,222);
 LabelAt(g,"Skydive   /   Estimates",16,146,14,mint,true);
 LabelAt(g,online?status:"Offline",248,147,13,mint,true);
 
 LabelAt(g,"Today    "+Duration(elapsed)+"    "+tasks+" tasks",16,171,14,white,true);
 LabelAt(g,"~"+Money(Value(elapsed)),242,171,15,mint,true);
 LabelAt(g,"~"+Tokens(elapsed).ToString("N0")+" tokens    •    "+Credits(elapsed).ToString("N2")+" credits",16,193,13,white);
 LabelAt(g,(running>0?"Latest":"Last")+"   "+lastSeconds.ToString("0.#")+"s    ~"+Tokens(lastSeconds).ToString("N0")+" tok    "+Pct(lastSeconds)+"    ~"+Money(Value(lastSeconds)),16,214,12,gray);
 using(var p=new Pen(Ink("39475B")))g.DrawLine(p,18,239,340,239);
 LabelAt(g,(synced?"Week":"Last 7 days")+"    ~"+Pct(week)+" of "+Hours.ToString("0.##")+"h",16,246,14,mint,true);
 LabelAt(g,"~"+Money(Value(week)),242,246,14,mint,true);
 LabelAt(g,Duration(week)+"   •   ~"+Tokens(week).ToString("N0")+" tok   •   "+Credits(week).ToString("N1")+" credits",16,268,12,white);
 LabelAt(g,rates[6]+" tok/s    •    "+rates[5]+" cr/min    •    "+(rates[3]>0?"$"+rates[3]+"/min":"$"+rates[7]+"/1k cr"),16,289,12,gray);
 LabelAt(g,"Listening outside tasks today    "+Duration(extra),16,309,13,mint,true);
 LabelAt(g,saveFailed?"History save error":manual?"Manual timer on":mic==true?"Mic active":mic==null?"Mic status unknown":"Mic inactive",16,333,12,white);
 LabelAt(g,manual?"Stop manual timer":mic==true?"Auto tracking":online?"Start manual timer":"Skydive offline",210,333,12,mint,true);
 }
 void Parse(string s,string path){
 if(s.Contains("\"type\":\"session_meta\"") && Field(s,"type")=="session_meta"){
 if(Field(s,"originator")=="Codex Desktop" && Field(s,"thread_source")!="guardian_review")desktop.Add(path);
 return;}

 string type=Field(s,"type");
 if(type!="event_msg" && type!="token_usage_record")return;
 DateTime t;
 if(!DateTime.TryParse(Field(s,"timestamp"),null,DateTimeStyles.RoundtripKind,out t))return;
 t=t.ToUniversalTime();
 string id=Field(s,"turn_id"),root=Field(s,"root_turn_id");
 string kind=type=="event_msg"?Field(s.Substring(Math.Max(0,s.IndexOf("\"payload\":{"))),"type"):type;
 if(kind=="task_started"||kind=="task_complete"||kind=="turn_aborted"||kind=="token_usage_record"){
 lastGPT=Math.Max(lastGPT,Epoch(t));
 if((kind=="task_started"||kind=="token_usage_record"&&busy.ContainsKey(id))&&id!=""&&(DateTime.UtcNow-t).TotalMinutes<15)busy[id]=Epoch(t);
 if(kind=="task_complete"||kind=="turn_aborted")busy.Remove(id);
 }
 if(!desktop.Contains(path))return;
 if(root=="")root=id;
 Job j;
 if(type=="token_usage_record"){
 if(!jobs.TryGetValue(root,out j)||id!=root)return;
 string response=Field(s,"response_id");
 int pos=s.IndexOf("\"usage\":{");
 if(pos<0||!seen.Add(response==""?s:response))return;
 string u=s.Substring(pos);
 j.input+=Num(u,"input_tokens"); j.cache+=Num(u,"cached_input_tokens");j.output+=Num(u,"output_tokens");j.last=t;
 return;
 }
 int i=s.IndexOf("\"payload\":{");
 if(i<0)return;
 string e=Field(s.Substring(i),"type");
 if(e=="token_count"&&t>stamp){
 int a=s.IndexOf("\"primary\":{");double q;
 if(a>=0 && double.TryParse(Field(s.Substring(a),"used_percent"),out q)){
 stamp=t;quota=q;minutes=Num(s.Substring(a),"window_minutes");reset=Num(s.Substring(a),"resets_at");}
 }
 if(root==""||id!=root)return;
 if(e=="task_started"&&!jobs.ContainsKey(root))jobs[root]=new Job{start=t,last=t};
 if((e=="task_complete"||e=="turn_aborted")&&jobs.TryGetValue(root,out j)&&j.end==default(DateTime)){
 j.end=t;j.state=e=="task_complete"?"Finished":"Stopped";}
 }
 byte[] buf=new byte[65536];
 void ReadLog(string path){
 long off;offsets.TryGetValue(path,out off);
 using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
 if(off>=f.Length)return;
 f.Position=off;
 var line=new System.Text.StringBuilder();
 int n;
 while((n=f.Read(buf,0,buf.Length))>0){
 int p=0;
 while(p<n){
 int k=Array.IndexOf(buf,(byte)10,p,n-p);
 int len=(k<0?n:k)-p;
 if(line.Length<4096)line.Append(System.Text.Encoding.UTF8.GetString(buf,p,Math.Min(4096-line.Length,len)));
 if(k<0)break;
 var s=line.ToString();line.Clear();
 if(s.StartsWith("{\"timestamp\"") && (s.Contains("\"type\":\"event_msg\"")||s.Contains("\"type\":\"token_usage_record\"")||s.Contains("\"type\":\"session_meta\""))) Parse(s,path);
 offsets[path]=f.Position-n+k+1;p=k+1;
 }
 }
 }
 }
 DateTime scan;
 List<string> paths=new List<string>();
 void Poll(){
 skyIds.Clear();online=false;
 foreach(var p in Process.GetProcessesByName("Skydive")){online=true;skyIds.Add(p.Id);p.Dispose();}
 gpt=false;foreach(var proc in Process.GetProcessesByName("ChatGPT")){gpt=true;proc.Dispose();}
 error=false;
 try{
 if(DateTime.Now>=scan){
 paths=!Directory.Exists(home)?new List<string>():Directory.GetFiles(home,"rollout-*.jsonl",SearchOption.AllDirectories).Where(x=>File.GetLastWriteTime(x)>=DateTime.Today).ToList();
 scan=DateTime.Now.AddSeconds(5);}
 foreach(string file in paths)try{ReadLog(file);}catch(IOException){error=true;}
 }catch(Exception){error=true;}
 Sky();Calibrate();
 }
 string Money(double v){return "$"+v.ToString(v>0&&v<.01?"0.0000":"0.00");}
 static Color Ink(string h){return ColorTranslator.FromHtml("#"+h);}
 string mint="64E3BD",white="F4F7FF",gray="A4B1C7";
 void LabelAt(Graphics g,string s,int x,int y,float size,string color,bool bold=false){
 using(var f=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
 using(var b=new SolidBrush(Ink(color)))g.DrawString(s,f,b,x,y);
 }
 void Section(Graphics g,bool here,int y){
 var group=jobs.Values.Where(z=>z.start.ToLocalTime()>=DateTime.Today).OrderByDescending(z=>z.start).ToList();
 var live=group.Where(z=>z.end==default(DateTime)&&(DateTime.UtcNow-z.last).TotalMinutes<15).ToList();
 var j=live.FirstOrDefault()??group.FirstOrDefault();
 string accent=here?"A6BCFF":mint;
 string state=!gpt?"Offline":j==null?"Idle":j.end!=default(DateTime)?j.state:live.Count==0?"Quiet":j.total==0?"Prompted":"Working";
 using(var b=new SolidBrush(Ink("202C40")))g.FillRectangle(b,10,y,340,93);
 LabelAt(g,"GPT   /   All desktop chats",16,y+6,14,accent,true);
 LabelAt(g,state+(live.Count>1?" ×"+live.Count:""),248,y+7,13,accent,true);
 var span=j==null?TimeSpan.Zero:((j.end!=default(DateTime)?j.end:gpt?DateTime.UtcNow:j.last)-j.start);
 LabelAt(g,group.Sum(z=>z.total).ToString("N0")+" tokens",16,y+28,17,white,true);
 LabelAt(g,"~"+Money(group.Sum(z=>z.Cost(rates))),242,y+28,16,white,true);
 LabelAt(g,j==null?"No tasks today":(live.Count>0?"Active":"Latest")+"   "+span.ToString(@"hh\:mm\:ss")+"    "+j.total.ToString("N0")+" tokens    ~"+Money(j.Cost(rates)),16,y+53,12,white);
 LabelAt(g,j==null?"":(j.input-j.cache).ToString("N0")+" in    "+j.cache.ToString("N0")+" cached    "+j.output.ToString("N0")+" out",16,y+71,12,gray);
 }
 protected override void OnPaint(PaintEventArgs e){
 var g=e.Graphics;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
 g.DrawRectangle(Pens.DimGray,0,0,359,464);
 using(var b=new SolidBrush(Ink(online?mint:gray)))g.FillEllipse(b,16,17,8,8);
 LabelAt(g,"SKYDIVE   /   TODAY",30,11,13,white,true);
 LabelAt(g,"⠿",188,9,16,gray);LabelAt(g,"Rates",239,11,13,gray,true);LabelAt(g,"–",295,6,20,gray);LabelAt(g,"×",327,6,20,gray);
 Section(g,true,40);SkyPanel(g);
 LabelAt(g,(points>0?"Learned "+Hours.ToString("0.##")+"h • ":"")+reason,14,365,11,points>0?mint:gray,true);
 LabelAt(g,"Calibrate",277,363,13,mint,true);
 bool valid=quota>=0&&(reset==0||DateTimeOffset.UtcNow.ToUnixTimeSeconds()<reset);
 LabelAt(g,valid?(minutes==10080?"Shared weekly":minutes+" min")+"   "+quota.ToString("0.#")+"% used":"Usage unavailable",14,401,14,white,true);
 LabelAt(g,valid?(100-quota).ToString("0.#")+"% left":"",257,401,16,mint,true);
 using(var b=new SolidBrush(Ink("303D51")))g.FillRectangle(b,16,428,328,6);
 if(valid)using(var b=new SolidBrush(Ink(mint)))g.FillRectangle(b,16,428,(int)(3.28*(100-quota)),6);
 LabelAt(g,error?"Some logs unavailable":valid?"Reported "+stamp.ToLocalTime().ToString("HH:mm"):"Waiting for data",14,441,12,gray);
 LabelAt(g,custom?"Estimated USD":"Sample rates • Edit in Rates",184,441,12,gray);
 }
 string Local(string file){return Path.Combine(Path.GetDirectoryName(config),file);}
 void Store(string name,string value){
 try{Directory.CreateDirectory(Path.GetDirectoryName(config));File.WriteAllText(Local(name),value);}catch{saveFailed=true;}
 }
 Point Clamp(Point p){
 var r=Screen.FromPoint(p).WorkingArea;
 return new Point(Math.Max(r.Left,Math.Min(r.Right-Width,p.X)),Math.Max(r.Top,Math.Min(r.Bottom-Height,p.Y)));
 }
 bool dragging;Point anchor;
 void Setup(){
 try{var p=File.ReadAllText(Local("position.txt")).Split(',');Location=Clamp(new Point(int.Parse(p[0]),int.Parse(p[1])));}catch{}
 try{var n=File.ReadAllText(Local("calibration.txt")).Split(' ').Select(double.Parse).ToArray();
 if(n.Length==4&&n[0]==rates[4]&&n[1]==rates[5]&&n[2]>=60&&n[3]>=2&&n[2]/n[3]<=36000){seconds=n[2];points=n[3];}}catch{}
 MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Left&&e.Y<39&&e.X<225){anchor=e.Location;dragging=Capture=true;}};
 MouseMove+=(s,e)=>{Cursor=e.Y<39&&e.X<225?Cursors.SizeAll:Cursors.Default;
 if(dragging&&Capture)Location=Clamp(new Point(MousePosition.X-anchor.X,MousePosition.Y-anchor.Y));};
 MouseUp+=(s,e)=>{if(dragging){dragging=Capture=false;Store("position.txt",Left+","+Top);}};
 }
 double seconds,points,baseUsed=-1,baseAt,baseReset,lastGPT,lastTick,checkedAt,barrier,latestSample;
 double Hours {get{return points>=2?seconds/(points*36):rates[4];}}
 List<Span> activity=new List<Span>();
 Dictionary<string,double> busy=new Dictionary<string,double>();
 bool blocked;
 string reason="Waiting for a weekly reading";
 void SaveRate(){Store("calibration.txt",string.Join(" ",new[]{rates[4],rates[5],seconds,points}));}
 void Cancel(string why){baseUsed=-1;reason=why;}
 void ClearRate(){seconds=points=0;SaveRate();Cancel("Waiting for a weekly reading");}
 static double Epoch(DateTime t){return (t.ToUniversalTime()-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;}
 void Observe(double at,double used,double cycle){
 if(blocked||at<=barrier||at<=latestSample||used<0||used>100)return;
 latestSample=at;
 if(baseUsed>=0&&(baseReset!=cycle||used<baseUsed||at-baseAt>14400))Cancel("Window changed");
 if(baseUsed>=0){
 double delta=used-baseUsed;
 var clipped=activity.Select(x=>new Span{a=x.a,b=Math.Min(at,x.b)}).ToList();
 double time=Union(clipped,baseAt);
 if(delta<=0)return;
 if(time<=0)Cancel("Unattributed usage");
 else if(delta<2){reason="Sampling • need 2 pts";return;}
 else if(time>=60&&time/delta>=3.6&&time/delta<=36000){
 seconds+=time;points+=delta;SaveRate();
 }else Cancel("Sample too short");
 }
 baseAt=at;baseUsed=used;baseReset=cycle;reason="Sampling Skydive only";
 }
 // Project numeric quota headers inside SQLite. Do not return log bodies.
 void ReadBalance(double now){
 if(now<checkedAt)return;checkedAt=now+5;
 string path=Path.Combine(Path.GetDirectoryName(home),"logs_2.sqlite");
 if(!File.Exists(path))return;
 IntPtr db=IntPtr.Zero,st=IntPtr.Zero;
 try{
 if(sqlite3_open_v2(System.Text.Encoding.UTF8.GetBytes(path+"\0"),out db,1,IntPtr.Zero)!=0)return;
 string fields="";
 foreach(string key in new[]{"used-percent","window-minutes","reset-at"}){
 string tag="x-codex-primary-"+key+"\"\u003a \"";
 fields+=",case when instr(v,'"+tag+"')>0 then cast(substr(v,instr(v,'"+tag+"')+"+tag.Length+",16) as real) else -1 end";
 }
 string sql="select ts"+fields+" from (select ts,feedback_log_body v from logs where id>(select max(id)-1500 from logs) and target='codex_http_client::client' and ts>="+(long)(now-90)+" and instr(feedback_log_body,'x-codex-primary-used-percent')>0 order by id desc limit 1)";
 if(sqlite3_prepare16_v2(db,sql,-1,out st,IntPtr.Zero)!=0||sqlite3_step(st)!=100)return;
 double at=sqlite3_column_double(st,0),q=sqlite3_column_double(st,1),cycle=sqlite3_column_double(st,3);
 if(sqlite3_column_double(st,2)!=10080||q<0||q>100||cycle<=now||at>now)return;
 if(at>Epoch(stamp)){stamp=DateTimeOffset.FromUnixTimeSeconds((long)at).UtcDateTime;quota=q;minutes=10080;reset=(long)cycle;}
 Observe(at,q,cycle);
 }catch{}finally{if(st!=IntPtr.Zero)sqlite3_finalize(st);if(db!=IntPtr.Zero)sqlite3_close(db);}
 }
 void Calibrate(){
 double now=Epoch(DateTime.UtcNow);
 bool gap=lastTick==0||now-lastTick>8||now<lastTick;
 lastTick=now;
 if(gap)barrier=now;
 foreach(var k in busy.Where(pair=>now-pair.Value>900).Select(pair=>pair.Key).ToArray())busy.Remove(k);
 blocked=error||!Directory.Exists(home)||busy.Count>0||now-lastGPT<90||status=="No data"||status=="Mic only";
 if(blocked||gap){
 barrier=now;Cancel(blocked?(busy.Count>0||now-lastGPT<90?"Paused • GPT activity":"Paused • missing data"):"Waiting for a weekly reading");
 }
 if(baseUsed>=0&&(now-baseAt>14400||baseReset>0&&now>=baseReset))Cancel("Waiting for a weekly reading");
 ReadBalance(now);
 }
 void BalanceDialog(){
 using(var d=new Form{Text="Skydive calibration",ClientSize=new Size(395,286),StartPosition=FormStartPosition.CenterScreen,TopMost=true,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false}){
 d.Controls.Add(new Label{Left=16,Top=14,Width=365,Height=144,Text=reason+"\n"+(points>0?"Learned from "+Duration(seconds)+" and "+points+" percentage points.":"Using your preset until a clean sample is available.")+"\n\nAutomatic readings can be sparse. You can enter weekly % LEFT before and after Skydive use. Wait for a 2-point change within 4 hours. Keep this meter open and avoid GPT on all devices. Only local logged activity can be excluded."});
 var n=new NumericUpDown{Left=210,Top=164,Width=128,Maximum=100,DecimalPlaces=2,Value=(decimal)(quota>=0&&quota<=100?100-quota:0)};
 d.Controls.Add(n);d.Controls.Add(new Label{Left=16,Top=168,Width=190,Text="Weekly remaining (%)"});
 d.Controls.Add(new Button{Text="Record reading",Left=210,Top=220,Width=145,Height=34,DialogResult=DialogResult.OK,Enabled=!blocked});
 d.Controls.Add(new Button{Text="Reset learning",Left=16,Top=220,Width=145,Height=34,DialogResult=DialogResult.Retry});
 var result=d.ShowDialog(this);
 if(result==DialogResult.Retry)ClearRate();
 if(result==DialogResult.OK){Poll();Observe(Epoch(DateTime.UtcNow),100-(double)n.Value,synced?reset:0);}
 Invalidate();
 }}

 void Settings(){
 using(var d=new Form{Text="Skydive Meter   /   Estimate settings",ClientSize=new Size(420,584),StartPosition=FormStartPosition.CenterScreen,TopMost=true,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog}){
 d.Controls.Add(new Label{Text="Skydive scenarios  •  approximate hours, not plan limits",Left=18,Top=16,Width=390});
 var presets=new ComboBox{Left=18,Top=42,Width=380,DropDownStyle=ComboBoxStyle.DropDownList};
 presets.Items.AddRange(new object[]{"Custom / current settings","Plus or Business Standard promo • 1 h","Pro 100 or Business Premium • 5 h","Pro 200 • 10 h","Pro 500 • 25 h","Pro 500 Fastest • 2.7 h"});presets.SelectedIndex=0;d.Controls.Add(presets);
 var values=new NumericUpDown[8];
 int[] order={4,5,6,7,3,0,1,2};
 for(int k=0;k<8;k++){
 int i=order[k],y=80+k*33+(k>=5?35:0);
 d.Controls.Add(new Label{Text=new[]{"Uncached input","Cached input","Output","Override USD/min (0 = off)","Weekly hours","Credits per minute","Assumed tokens per second","USD per 1,000 credits"}[i],Left=18,Top=y+3,Width=220});
 values[i]=new NumericUpDown{Left=248,Top=y,Width=150,DecimalPlaces=4,Maximum=100000,Minimum=i==4?.0001m:0,Value=(decimal)rates[i],Increment=.1m};d.Controls.Add(values[i]);}
 presets.SelectedIndexChanged+=(s,e)=>{int i=presets.SelectedIndex;if(i>0){values[4].Value=new decimal[]{0,1,5,10,25,2.7m}[i];values[5].Value=i==5?500:50;values[3].Value=0;}};
 d.Controls.Add(new Label{Text="GPT   /   USD per million tokens",Left=18,Top=251,Width=380});
 d.Controls.Add(new Label{Text="Rates apply to all visible history. Use your credit pack price. Token speed and weekly hours are assumptions. Task intervals count once even when they overlap. Estimates are not charges.",Left=18,Top=388,Width=380,Height=74});
 d.Controls.Add(new Button{Text="Save rates",DialogResult=DialogResult.OK,Left=280,Top=538,Width=118,Height=32});
 var forecast=new Label{Left=18,Top=460,Width=384,Height=72};d.Controls.Add(forecast);
 Action refresh=()=>{
 double pool=((double)values[4].Value==rates[4]&&(double)values[5].Value==rates[5]?Hours:(double)values[4].Value)*3600,remaining=pool*(100-quota)/100;
 forecast.Text="If all remaining usage goes to Skydive at this rate"+Environment.NewLine+
 (synced&&quota>=0?"Approx. "+Duration(remaining)+" left":"Weekly balance unavailable")+
 (lastSeconds>0&&status!="No data"?Environment.NewLine+"Tasks like the last one: "+Math.Floor(pool/lastSeconds).ToString("N0")+" per full week"+(synced&&quota>=0?", "+Math.Floor(remaining/lastSeconds).ToString("N0")+" left":""):"");};
 values[5].ValueChanged+=(s,e)=>refresh();values[4].ValueChanged+=(s,e)=>refresh();refresh();
 if(d.ShowDialog(this)==DialogResult.OK){
 bool changed=rates[4]!=(double)values[4].Value||rates[5]!=(double)values[5].Value;
 rates=values.Select(v=>(double)v.Value).ToArray();custom=true;if(changed)ClearRate();
 try{Directory.CreateDirectory(Path.GetDirectoryName(config));File.WriteAllLines(config,rates.Select(v=>v.ToString()));}catch{MessageBox.Show("Rates saved for this run only.");}
 }
 }}
 Meter(){
 Text="Skydive Meter";ClientSize=new Size(360,465);FormBorderStyle=FormBorderStyle.None;TopMost=true;DoubleBuffered=true;BackColor=Ink("121B2B");StartPosition=FormStartPosition.Manual;
 var r=Screen.PrimaryScreen.WorkingArea;Location=new Point(r.Left+14,r.Bottom-Height-14);
 try{var a=File.ReadAllLines(config).Select(double.Parse).ToArray();if(a.Length==3)a=a.Concat(new double[]{0}).ToArray();if(a.Length==4)a=a.Concat(rates.Skip(4)).ToArray();if(a.Length==8&&a[4]>0&&a.All(v=>v>=0&&v<=100000)){rates=a;custom=true;}}catch{}
 Setup();
 MouseClick+=(s,e)=>{if(e.Y>=360&&e.Y<391&&e.X>=260){BalanceDialog();return;}if(e.Y>=328&&e.Y<=357&&e.X>=200&&online&&(manual||mic!=true)){
 manual=!manual;Poll();Invalidate();return;}
 if(e.Y>39)return;if(e.X>=321)Close();else if(e.X>=284)WindowState=FormWindowState.Minimized;else if(e.X>=225)Settings();};
 FormClosing+=(s,e)=>SaveMic();
 var timer=new System.Windows.Forms.Timer{Interval=1000};timer.Tick+=(s,e)=>{Poll();Invalidate();};timer.Start();
 }
 [STAThread]static void Main(){
 CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;Application.EnableVisualStyles();
 bool first;using(var mutex=new Mutex(true,"SkydiveMeterPublic2",out first)){if(first)Application.Run(new Meter());}
 }
}

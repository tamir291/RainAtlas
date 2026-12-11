using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using UnityEngine;
using BepInEx;

[BepInPlugin("local.rainatlas","Rain Atlas","1.0.0")]
public partial class Atlas : BaseUnityPlugin {
 class Cell {
  public string id,spawns="";
  public Vector2 pos,size;
  public Texture2D texture;
  public bool shelter,gate;
  public Vector2 Center {get{return pos+size/2;}}
 }
 class Edge {public Cell a,b; public Vector2 x,y;}
 Dictionary<string,Cell> rooms=new Dictionary<string,Cell>(StringComparer.OrdinalIgnoreCase);
 List<Edge> edges=new List<Edge>();
 Dictionary<string,Vector2> bounds=new Dictionary<string,Vector2>();
 Dictionary<string,string> dens=new Dictionary<string,string>();
 string data,region,cat,selected,notice;
 float until,zoom=1;
 bool full,mini=true,labels=true,links=true;
 Vector2 center,player;
 Cell current;
 RainWorldGame game;
 static float N(string x){return float.Parse(x,CultureInfo.InvariantCulture);}
 static Vector2 V(float x,float y){return new Vector2(x,y);}
 static Color C(int r,int g,int b,int a=255){return new Color32((byte)r,(byte)g,(byte)b,(byte)a);}
 void Note(string s){notice=s;until=Time.realtimeSinceStartup+4;Logger.LogInfo(s);}
 void OnEnable(){
  data=Path.Combine(Path.GetDirectoryName(Info.Location),"AtlasData");
  On.RainWorldGame.Update+=Tick;
  SetupLoad();
  Logger.LogInfo("Atlas ready "+data);
 }
 void Metadata(string name,int depth=0){
  string path=Path.Combine(data,name+"-"+region+".txt");
  if(!File.Exists(path)||depth>2)return;
  foreach(string line in File.ReadAllLines(path)){
   var p=line.Split(new[]{' '},3);
   if(p[0]=="copy")Metadata(p[1],depth+1);
   else if(p[0]=="den"){
    if(depth!=0)continue;
    string s;
    dens[p[1]]=dens.TryGetValue(p[1],out s)?s+", "+p[2]:p[2];
   } else bounds[p[0]]=V(N(p[1]),-N(p[2]));
  }
 }
 void Terrain(Cell c){
  var path=AssetManager.ResolveFilePath("world/"+(c.gate?"gates":c.id.Split('_')[0]+"-rooms")+"/"+c.id+".txt");
  if(!File.Exists(path))return;
  var lines=new string[12];
  using(var reader=File.OpenText(path)){
   for(int i=0;i<12;i++){
    lines[i]=reader.ReadLine();
    if(lines[i]==null)return;
   }
  }

  var dims=lines[1].Split('|')[0].Split('*');
  int w=int.Parse(dims[0]),h=int.Parse(dims[1]);
  var tiles=lines[11].Split('|');
  if(w<=0||h<=0||w>4096||h>4096||tiles.Length<w*h)return;
  c.pos+=(c.size-V(w,h))/2;
  c.size=V(w,h);
  Vector2 origin;
  if(bounds.TryGetValue(c.id,out origin)){
   float left=99999,top=99999;
   foreach(string camera in lines[3].Split('|')){
    var v=camera.Split(',');
    if(v.Length>=2){left=Mathf.Min(left,N(v[0]));top=Mathf.Min(top,N(v[1]));}
   }
   if(left<99999)c.pos=origin-V(left,top)/20;
  }
  var pixels=new Color32[w*h];
  for(int x=0;x<w;x++)for(int y=0;y<h;y++){
   string t=tiles[x*h+y];
   pixels[(h-1-y)*w+x]=t.StartsWith("1")?C(22,39,51):
    t.Contains(",4")?C(255,215,97):t.StartsWith("3")||t.Contains(",1")||t.Contains(",2")?C(146,211,196):C(65,110,123);
  }
  c.texture=new Texture2D(w,h,TextureFormat.RGBA32,false);
  c.texture.filterMode=FilterMode.Point;
  c.texture.SetPixels32(pixels);c.texture.Apply(false,true);
 }
 void Load(string r){
  foreach(var c in rooms.Values)if(c.texture)Destroy(c.texture);
  rooms.Clear();edges.Clear();bounds.Clear();dens.Clear();region=r;selected=null;
  Metadata(cat);
  string prefix="world/"+r+"/map_"+r;
  string path=AssetManager.ResolveFilePath(prefix+"-"+cat+".txt");
  if(!File.Exists(path))path=AssetManager.ResolveFilePath(prefix+".txt");
  var lines=File.ReadAllLines(path);
  foreach(var line in lines){
   var p=line.Split(':');
   if(p.Length<2||p[0]=="Connection")continue;
   var f=p[1].Split(new[]{"><"},StringSplitOptions.None);
   if(f.Length<4)continue;
   string id=p[0].Trim();
   try{
    var c=new Cell{id=id,gate=id.StartsWith("GATE_"),shelter=System.Text.RegularExpressions.Regex.IsMatch(id,@"_S\d"),size=V(48,35),pos=V(N(f[2]),-N(f[3]))/2-V(24,17.5f)};
    if(dens.ContainsKey(id))c.spawns=dens[id];
    rooms[id]=c;
    Terrain(c);
   }catch(Exception e){Logger.LogWarning(id+" "+e.Message);}
  }
  foreach(var line in lines)if(line.StartsWith("Connection:")){
   var p=line.Substring(11).Trim().Split(',');
   Cell a,b;
   if(p.Length<6||!rooms.TryGetValue(p[0],out a)||!rooms.TryGetValue(p[1],out b))continue;
   edges.Add(new Edge{a=a,b=b,x=a.pos+V(N(p[2]),a.size.y-N(p[3])),y=b.pos+V(N(p[4]),b.size.y-N(p[5]))});
  }
  Logger.LogInfo(region+" rooms "+rooms.Count+" connections "+edges.Count+" metadata "+bounds.Count);
 }
 bool away;
 string home;
 void Browse(int direction){
  var names=new List<string>();
  foreach(var file in Directory.GetFiles(data,cat+"-*.txt"))
   names.Add(Path.GetFileNameWithoutExtension(file).Substring(cat.Length+1));
  names.Sort();
  if(names.Count==0)return;
  string target=direction==0?home:names[(names.IndexOf(region)+direction+names.Count)%names.Count];
  try{
   Load(target);
   if(rooms.Count==0)throw new IOException();
   away=target!=home;
   if(!away){center=player;return;}
   Vector2 min=V(100000,100000),max=-min;
   foreach(var c in rooms.Values){min=Vector2.Min(min,c.pos);max=Vector2.Max(max,c.pos+c.size);}
   center=(min+max)/2;
   zoom=Mathf.Clamp(Mathf.Min(Screen.width/(max.x-min.x),(Screen.height-120)/(max.y-min.y)),.1f,2);
  }catch(Exception){Load(home);away=false;center=player;Note("Region unavailable");}
 }
 void Tick(On.RainWorldGame.orig_Update orig,RainWorldGame g){
  if(g!=game){game=g;current=null;region=null;full=false;away=false;}
  if(full)return;
  orig(g);
  if(!g.IsStorySession||g.Players.Count==0)return;
  var p=g.Players[0].realizedCreature as Player;
  if(p==null||p.room==null||p.room.world.region==null)return;
  try{
   cat=g.StoryCharacter.value.ToLowerInvariant();
   string r=p.room.world.region.name;
   home=r;if(region!=r)Load(r);
   if(rooms.TryGetValue(p.room.abstractRoom.name,out current))
    player=current.pos+V(p.mainBodyChunk.pos.x/20,current.size.y-p.mainBodyChunk.pos.y/20);
   RestorePlayer(g,p);
  }catch(Exception e){Logger.LogError(e);current=null;}
 }
 void Update(){
  if(game==null||game.manager.currentMainLoop!=game){full=false;current=null;return;}
  if(Input.GetKeyDown(KeyCode.F9))QuickLoad();
  if(Input.GetKeyDown(KeyCode.F5))QuickSave();
  if(current==null)return;
  if(Input.GetKeyDown(KeyCode.F6))mini=!mini;
  if(Input.GetKeyDown(KeyCode.M)||full&&Input.GetKeyDown(KeyCode.Escape)){
   if(away){Browse(0);zoom=1;}
   full=!full;center=player;selected=null;Cursor.visible=full;
  }
  if(full){
   if(Input.GetKeyDown(KeyCode.Space)){if(away)Browse(0);center=player;zoom=1;}
   if(Input.GetKeyDown(KeyCode.PageDown))Browse(1);
   if(Input.GetKeyDown(KeyCode.PageUp))Browse(-1);
   if(Input.GetKeyDown(KeyCode.L))labels=!labels;
   if(Input.GetKeyDown(KeyCode.C))links=!links;
   Cursor.visible=true;
  }
 }
 static void Box(Rect r,Color color){
  GUI.color=color;GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=Color.white;
 }
 // Rotated IMGUI textures can extend beyond BeginGroup under Unity Mono.
 static bool Clip(float p,float q,ref float start,ref float end){
  if(Mathf.Abs(p)<.00001f)return q>=0;
  if(p<0)start=Mathf.Max(start,q/p);
  else end=Mathf.Min(end,q/p);
  return start<=end;
 }
 static void Line(Vector2 a,Vector2 b,Color color,Vector2 size){
  Vector2 delta=b-a;
  float start=0,end=1;
  if(!Clip(-delta.x,a.x-2,ref start,ref end)||
     !Clip(delta.x,size.x-2-a.x,ref start,ref end)||
     !Clip(-delta.y,a.y-2,ref start,ref end)||
     !Clip(delta.y,size.y-2-a.y,ref start,ref end))return;
  b=a+delta*end;
  a+=delta*start;
  var d=b-a;var old=GUI.matrix;
  GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg,a);
  Box(new Rect(a.x,a.y,d.magnitude,1.6f),color);GUI.matrix=old;
 }
 void OnGUI(){
  if(current!=null&&(full||mini)){
   Rect rect=full?new Rect(0,0,Screen.width,Screen.height):new Rect(Screen.width-294,20,274,188);
   GUI.BeginGroup(rect);
   try{Draw(rect.size);}finally{GUI.EndGroup();}
  }
  if(Time.realtimeSinceStartup<until&&notice!=null)GUI.Box(new Rect(Screen.width/2-210,70,420,32),notice);
 }
 void Draw(Vector2 size){
  Rect panel=new Rect(Vector2.zero,size);
  var e=Event.current;
  Vector2 half=size/2;
  if(full){
   if(e.type==EventType.ScrollWheel){
    float before=zoom;zoom=Mathf.Clamp(zoom*Mathf.Pow(1.13f,-e.delta.y),.1f,14);
    center+=(e.mousePosition-half)*(1/before-1/zoom);e.Use();
   }
   if(e.type==EventType.MouseDrag&&e.button==0){center-=e.delta/zoom;e.Use();}
   if(e.type==EventType.MouseDown&&e.button==1)selected=null;
  }
  float z=full?zoom:1.55f;
  Vector2 offset=half-(full?center:player)*z;
  Box(panel,C(6,13,22,full?250:218));
  if(links)foreach(var edge in edges){
   var a=edge.x*z+offset;var b=edge.y*z+offset;
   if(Mathf.Max(a.x,b.x)<0||Mathf.Min(a.x,b.x)>size.x||Mathf.Max(a.y,b.y)<0||Mathf.Min(a.y,b.y)>size.y)continue;
   Line(a,b,C(160,206,214,180),size);
  }
  Cell hover=null;
  foreach(var c in rooms.Values){
   var r=new Rect(offset+c.pos*z,c.size*z);
   if(!panel.Overlaps(r))continue;
   bool over=full&&r.Contains(e.mousePosition);
   if(over){hover=c;if(e.type==EventType.MouseDown&&e.button==0)selected=c.id;}
   Color tint=c==current?C(91,255,209):over||selected==c.id?Color.white:c.gate?C(238,152,98):c.shelter?C(255,215,95):C(86,131,150);
   Box(new Rect(r.x-1,r.y-1,r.width+2,r.height+2),tint);
   if(c.texture)GUI.DrawTexture(r,c.texture);
   if(c.gate||c.shelter)Box(new Rect(r.center-V(3,3),V(6,6)),tint);
   if(full&&labels&&(z>=1||c.gate||c.shelter||c==current)){
    GUI.color=tint;GUI.Label(new Rect(r.x,r.y-19,150,22),c.id);GUI.color=Color.white;
   }
  }
  if(!away){
  Vector2 dot=offset+player*z;
  Box(new Rect(dot-V(6,6),V(12,12)),Color.black);
  Box(new Rect(dot-V(4,4),V(8,8)),C(89,255,196));
  }
  Box(new Rect(0,0,size.x,28),C(12,25,37));
  GUI.Label(new Rect(10,3,size.x-10,24),region+"   /   "+(away?"Overview":current.id)+(full?"      M  Close     Wheel  Zoom     Drag  Pan     Space  Center     L  Labels     C  Paths     PgUp / PgDn  Region":"     M  Atlas"));
  if(full){
   Cell c=hover??(selected==null?(away?null:current):rooms[selected]);
   Box(new Rect(0,size.y-65,size.x,65),C(12,25,37));
   GUI.Label(new Rect(12,size.y-62,size.x-24,60),c==null?"Select a room     Space  Return to player":c.id+(c.shelter?"   Shelter":c.gate?"   Gate":"")+"    |    "+(c.spawns==""?"No spawn data":c.spawns)+"\nF5  Quick save     F9  Quick load     F6  Minimap");
  }
 }
}

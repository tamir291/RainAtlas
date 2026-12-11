using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

public partial class Atlas {
 ConfigEntry<int> savedWidth,savedHeight,savedAlpha,savedX,savedY,atlasAlpha;
 int opacity;
 float fractionX,fractionY;
 bool editing,dragging,resizing;
 Vector2 dragStart;
 Rect original;
 GUIStyle type;
 readonly List<Rect> occupied=new List<Rect>();
 readonly Color ivory=C(233,231,207),mist=C(158,191,182),ink=C(8,15,18,241);

 void BindLayout(){
  atlasAlpha=Config.Bind("Map","AtlasOpacity",96,"Large map opacity in percent");
  savedWidth=Config.Bind("Map","Width",274,"Minimap width");
  savedHeight=Config.Bind("Map","Height",188,"Minimap height");
  savedAlpha=Config.Bind("Map","Opacity",60,"Minimap opacity in percent");
  savedX=Config.Bind("Map","Horizontal",1000,"Horizontal anchor 0-1000");
  savedY=Config.Bind("Map","Vertical",0,"Vertical anchor 0-1000");
  ReadLayout();
 }
 void ReadLayout(){
  width=Mathf.Clamp(savedWidth.Value,160,900);
  height=Mathf.Clamp(savedHeight.Value,100,700);
  opacity=Mathf.Clamp(savedAlpha.Value,5,100);
  fractionX=Mathf.Clamp01(savedX.Value/1000f);
  fractionY=Mathf.Clamp01(savedY.Value/1000f);
 }
 void FinishEdit(bool save){
  editing=dragging=resizing=Cursor.visible=false;
  if(!save){ReadLayout();return;}
  savedX.Value=Mathf.RoundToInt(fractionX*1000);
  savedY.Value=Mathf.RoundToInt(fractionY*1000);
  savedWidth.Value=width;
  savedHeight.Value=height;
  savedAlpha.Value=opacity;
  Config.Save();
  mini=true;
  Note("Minimap saved   "+width+" x "+height+"   "+opacity+"%");
 }
 Rect MiniRect(){
  int w=Mathf.Min(width,Screen.width-24),h=Mathf.Min(height,Screen.height-24);
  return new Rect(12+Mathf.Round(fractionX*(Screen.width-w-24)),
                  12+Mathf.Round(fractionY*(Screen.height-h-24)),w,h);
 }
 void EditLayout(Rect rect){
  var e=Event.current;
  if(e.type==EventType.ScrollWheel){
   opacity=Mathf.Clamp(opacity-(int)Mathf.Sign(e.delta.y)*5,5,100);
   e.Use();
  }
  if(e.type==EventType.MouseDown&&e.button==0&&rect.Contains(e.mousePosition)){
   dragStart=e.mousePosition;
   original=rect;
   resizing=dragStart.x>rect.xMax-28&&dragStart.y>rect.yMax-28;
   dragging=true;
   e.Use();
  }
  if(e.type==EventType.MouseUp)dragging=false;
  if(dragging&&e.type==EventType.MouseDrag){
   Vector2 delta=e.mousePosition-dragStart;
   var pos=original.position;
   if(resizing){
    width=Mathf.Clamp(Mathf.RoundToInt(original.width+delta.x),160,Mathf.Min(900,Screen.width-24));
    height=Mathf.Clamp(Mathf.RoundToInt(original.height+delta.y),100,Mathf.Min(700,Screen.height-24));
   }else pos+=delta;
   fractionX=Mathf.Clamp01((pos.x-12)/Mathf.Max(1,Screen.width-width-24));
   fractionY=Mathf.Clamp01((pos.y-12)/Mathf.Max(1,Screen.height-height-24));
   e.Use();
  }
 }
 // Keep measured terrain intact. Move a conflicting room to the closest free side.
 void SeparateRooms(){
  var placed=new List<Rect>();
  foreach(var cell in rooms.Values){
   Vector2 start=cell.pos;
   var candidate=new Rect(start,cell.size);
   if(placed.Exists(candidate.Overlaps)){
    float best=float.PositiveInfinity;
    foreach(var r in placed){
     foreach(var point in new[]{V(r.xMax,start.y),V(r.xMin-cell.size.x,start.y),
                                V(start.x,r.yMax),V(start.x,r.yMin-cell.size.y)}){
      float cost=(point-start).sqrMagnitude;
      if(cost>=best)continue;
      candidate.position=point;
      if(placed.Exists(candidate.Overlaps))continue;
      cell.pos=point;
      best=cost;
     }
    }
   }
   placed.Add(new Rect(cell.pos-V(3,3),cell.size+V(6,6)));
  }
 }
 // Five columns per glyph, low bit at the top. Render at integer multiples.
 const string alphabet="ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_-";
 static readonly string[] strokes={
  "7e0909097e","7f49494936","3e41414122","7f4141221c","7f49494941","7f09090901",
  "3e41495172","7f0808087f","41417f4141","2040413f01","7f08142241","7f40404040",
  "7f020c027f","7f0408107f","3e4141413e","7f09090906","3e4151215e","7f09192946",
  "2649494932","01017f0101","3f4040403f","1f2040201f","7f2018207f","6314081463",
  "0304780403","6151494543","3e5149453e","00427f4000","6249514946","2241494936",
  "1814127f10","2745454539","3e49494932","0161090503","3649494936","264949493e",
  "4040404040","0808080808"
 };
 Texture2D letters;
 int PixelScale {get{return Mathf.Clamp(Screen.height/450,2,4);}}
 void MakeLetters(){
  letters=new Texture2D(6*alphabet.Length,8,TextureFormat.RGBA32,false);
  letters.filterMode=FilterMode.Point;
  var pixels=new Color32[letters.width*8];
  for(int n=0;n<alphabet.Length;n++)for(int x=0;x<5;x++){
   int mask=System.Convert.ToInt32(strokes[n].Substring(2*x,2),16);
   for(int y=0;y<7;y++)if((mask&(1<<y))!=0)pixels[(6-y)*letters.width+6*n+x]=Color.white;
  }
  letters.SetPixels32(pixels);
  letters.Apply(false,true);
 }
 void RoomName(Rect r,string value,Color color){
  if(Event.current.type!=EventType.Repaint)return;
  if(!letters)MakeLetters();
  int scale=PixelScale;
  float x=Mathf.Round(r.x),y=Mathf.Round(r.center.y-3.5f*scale);
  GUI.color=color;
  for(int i=0;i<value.Length;i++){
   char ch=value[i];
   int index=alphabet.IndexOf(char.ToUpperInvariant(ch));
   if(index<0||x+5*scale>r.xMax){
    GUI.color=Color.white;
    TextAt(new Rect(x,r.y,r.xMax-x,r.height),value.Substring(i),color);
    return;
   }
   GUI.DrawTextureWithTexCoords(new Rect(x,y,5*scale,7*scale),letters,
    new Rect(6f*index/letters.width,0,5f/letters.width,7f/8));
   x+=6*scale;
  }
  GUI.color=Color.white;
 }
 void OnDestroy(){if(letters)Destroy(letters);}
 void TextAt(Rect r,string value,Color color){
  r.x=Mathf.Round(r.x);r.y=Mathf.Round(r.y);
  type.normal.textColor=color;
  GUI.Label(r,value,type);
 }
 void Frame(Rect r,Color color){
  Box(new Rect(r.x,r.y,r.width,1),color);
  Box(new Rect(r.x,r.yMax-1,r.width,1),color);
  Box(new Rect(r.x,r.y,1,r.height),color);
  Box(new Rect(r.xMax-1,r.y,1,r.height),color);
 }
 void OnGUI(){
  if(current==null&&Time.realtimeSinceStartup>=until)return;
  if(type==null){
   type=new GUIStyle(GUI.skin.label);
   type.font=Resources.GetBuiltinResource<Font>("Arial.ttf");
   type.alignment=TextAnchor.MiddleLeft;
   type.padding=new RectOffset();
   type.wordWrap=false;
   type.clipping=TextClipping.Clip;
  }
  type.fontSize=Mathf.Clamp(Screen.height/60,16,30);
  if(current!=null&&(full||mini||editing)){
   if(editing)EditLayout(MiniRect());
   Rect rect=full?new Rect(0,0,Screen.width,Screen.height):MiniRect();
   GUI.BeginGroup(rect);
   try{Draw(rect.size);}finally{GUI.EndGroup();}
   if(editing){
    Frame(rect,ivory);
    Box(new Rect(rect.xMax-20,rect.yMax-20,20,20),shelterColor);
    float y=rect.center.y<Screen.height/2?Screen.height-78:10;
    Box(new Rect(10,y,Screen.width-20,68),ink);
    TextAt(new Rect(24,y+3,Screen.width-48,30),"MINIMAP     "+width+" × "+height+"     /     "+opacity+"%     /     Drag to move     ·     Gold corner to resize",ivory);
    TextAt(new Rect(24,y+34,Screen.width-48,30),"Wheel   Opacity       Enter   Save       "+keys[KeyCode.Escape]+"   Cancel",mist);
   }
  }
  if(!editing&&!full&&Time.realtimeSinceStartup<until&&notice!=null){
   var banner=new Rect(Screen.width/2-250,full?54:14,500,40);
   if(!full&&banner.Overlaps(MiniRect()))banner.y=Screen.height-56;
   Box(banner,ink);
   TextAt(new Rect(banner.x+12,banner.y,476,40),notice,ivory);
  }
 }
 Color Fade(Color c,float alpha){
  c.a*=alpha;
  return c;
 }
 void Draw(Vector2 size){
  float bar=type.fontSize+16;
  float top=full?bar+10:bar;
  float bottom=full?bar*2+8:0;
  Vector2 area=V(size.x,size.y-top-bottom);
  var viewport=new Rect(0,top,area.x,area.y);
  float alpha=full?Mathf.Clamp(atlasAlpha.Value,10,100)*.01f:opacity*.01f;
  Box(new Rect(Vector2.zero,size),Fade(C(6,13,16,full?246:117),alpha));
  GUI.BeginGroup(viewport);
  Cell hover;
  try{hover=TerrainView(area,alpha);}finally{GUI.EndGroup();}
  var header=new Rect(0,0,size.x,top);
  Box(header,Fade(C(13,25,28,226),alpha));
  Box(new Rect(0,top-1,size.x,1),Fade(mist,alpha*.6f));
  var title=away?region:current.id;
  RoomName(new Rect(12,0,size.x-24,top),title,Fade(ivory,full?1:Mathf.Sqrt(alpha)));
  if(!full){
   Frame(new Rect(Vector2.zero,size),Fade(mist,alpha*.7f));
   string hint=keys[KeyCode.F7]+"  /  HUD";
   float w=type.CalcSize(new GUIContent(hint)).x;
   if(w+title.Length*6*PixelScale+40<size.x)
    TextAt(new Rect(size.x-w-12,0,w+2,top),hint,Fade(mist,alpha));
   return;
  }
  float start=title.Length*6*PixelScale+30;
  TextAt(new Rect(start,0,size.x-start-110,top),help,mist);
  RoomName(new Rect(size.x-86,0,82,top),"ATLAS",mist);
  Cell c=hover??(selected==null?(away?null:current):rooms[selected]);
  float y=size.y-bottom;
  Box(new Rect(0,y,size.x,bottom),ink);
  Box(new Rect(0,y,size.x,1),Fade(mist,.5f));
  string info=c==null?returnHelp:c.id+(c.shelter?"   Shelter":c.gate?"   Gate":"")+"     "+c.spawns;
  if(Time.realtimeSinceStartup<until&&notice!=null)info=notice;
  TextAt(new Rect(16,y+4,size.x-32,bar),info,ivory);
  TextAt(new Rect(16,y+4+bar,size.x-32,bar),saveHelp.Trim()+"     "+keys[KeyCode.F7]+"  Minimap layout",mist);
 }
 Cell TerrainView(Vector2 size,float alpha){
  Rect panel=new Rect(Vector2.zero,size);
  var e=Event.current;
  Vector2 half=size/2;
  if(full){
   if(e.type==EventType.ScrollWheel){
    if(e.shift){
     atlasAlpha.Value=Mathf.Clamp(atlasAlpha.Value-(int)Mathf.Sign(e.delta.y)*5,10,100);
     Note("Atlas opacity   "+atlasAlpha.Value+"%");
     e.Use();
    }else{
    float before=zoom;
    zoom=Mathf.Clamp(zoom*Mathf.Pow(1.13f,-e.delta.y),.1f,14);
    center+=(e.mousePosition-half)*(1/before-1/zoom);
    e.Use();
    }
   }
   if(e.type==EventType.MouseDrag&&e.button==0){center-=e.delta/zoom;e.Use();}
   if(e.type==EventType.MouseDown&&e.button==1)selected=null;
  }
  float z=full?zoom:1.55f;
  Vector2 offset=half-(full?center:player)*z;
  if(links)foreach(var edge in edges)
   Line(edge.x*z+offset,edge.y*z+offset,Fade(pathColor,alpha),size);
  Cell hover=null;
  occupied.Clear();
  foreach(var c in rooms.Values){
   var r=new Rect(offset+c.pos*z,c.size*z);
   if(!panel.Overlaps(r))continue;
   occupied.Add(r);
   bool over=full&&r.Contains(e.mousePosition);
   if(over){hover=c;if(e.type==EventType.MouseDown&&e.button==0)selected=c.id;}
   Color tint=c==current?marker:over||selected==c.id?ivory:c.gate?gateColor:c.shelter?shelterColor:mist;
   if(c.texture){
    GUI.color=Fade(Color.white,alpha);
    GUI.DrawTexture(r,c.texture);
    GUI.color=Color.white;
   }
   Frame(r,Fade(tint,alpha));
   if(c==current&&r.width>18&&r.height>18){
    foreach(float x in new[]{r.xMin,r.xMax})foreach(float y in new[]{r.yMin,r.yMax}){
     Box(new Rect(x==r.xMin?x:x-8,y-1,8,2),Fade(ivory,alpha));
     Box(new Rect(x-1,y==r.yMin?y:y-8,2,8),Fade(ivory,alpha));
    }
   }
   if((c.gate||c.shelter)&&r.width>=6&&r.height>=6)
   {
    var old=GUI.matrix;
    if(c.shelter)GUIUtility.RotateAroundPivot(45,r.center);
    Frame(new Rect(r.center-V(4,4),V(8,8)),Fade(tint,alpha));
    GUI.matrix=old;
   }
  }
  if(!away){
   Vector2 dot=offset+player*z;
   var target=new Rect(dot-V(7,7),V(14,14));
   occupied.Add(target);
   Box(target,Fade(Color.black,alpha));
   Box(new Rect(dot-V(4,4),V(8,8)),Fade(marker,Mathf.Sqrt(alpha)));
  }
  if(full&&labels){
   for(int pass=0;pass<3;pass++)foreach(var c in rooms.Values){
    int priority=c==hover||c==current||c.id==selected?0:c.gate||c.shelter?1:2;
    if(priority!=pass||priority==2&&z<.85f)continue;
    var room=new Rect(offset+c.pos*z,c.size*z);
    if(!panel.Overlaps(room))continue;
    float w=6*PixelScale*c.id.Length+12;
    float h=7*PixelScale+8;
    var label=new Rect(Mathf.Round(room.center.x-w/2),Mathf.Floor(room.y-h-2),w,h);
    for(int side=0;side<2;side++){
     if(side==1)label.y=Mathf.Ceil(room.yMax+2);
     if(label.x<0||label.y<0||label.xMax>size.x||label.yMax>size.y||occupied.Exists(label.Overlaps))continue;
     occupied.Add(label);
     Box(label,ink);
     RoomName(new Rect(label.x+6,label.y,w-8,h),c.id,c.gate?gateColor:c.shelter?shelterColor:ivory);
     break;
    }
   }
  }
  return hover;
 }
}

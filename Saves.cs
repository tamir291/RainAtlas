using System;
using System.IO;
using UnityEngine;

public partial class Atlas {
 [Serializable] public class Snapshot {
  public string state,room,character,mods,checksum;
  public int rain,length,food,quarter;
  public Vector2 head,body;
 }
 float deadline;
 void ResetLoad(){
  pending=null;
  restoring=null;
 }
 static string Mods(){
  var ids=new System.Collections.Generic.List<string>();
  foreach(var mod in ModManager.ActiveMods)ids.Add(mod.id+"@"+mod.version);
  return "1:"+string.Join("|",ids.ToArray());
 }
 static string Digest(Snapshot snap){
  string old=snap.checksum;
  snap.checksum="";
  try{
   using(var hash=System.Security.Cryptography.SHA256.Create()){
    return Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(snap))));
   }
  }finally{snap.checksum=old;}
 }
 Snapshot ReadSlot(string path){
  if(!File.Exists(path))return null;
  try{
   var snap=JsonUtility.FromJson<Snapshot>(File.ReadAllText(path));
   if(snap==null||string.IsNullOrEmpty(snap.room)||snap.length<=0||
      string.IsNullOrEmpty(snap.state)||!snap.state.Contains("<svA>")||
      !(Vector2.Distance(snap.head,snap.body)<150))return null;
   if(!string.IsNullOrEmpty(snap.mods)&&snap.checksum!=Digest(snap))return null;
   return snap;
  }catch(Exception e){Logger.LogWarning(e.Message);return null;}
 }
 Snapshot pending;
 RainWorldGame restoring;
 string Slot {
  get{
   var dir=Path.Combine(Application.persistentDataPath,"RainAtlas");
   Directory.CreateDirectory(dir);
   return Path.Combine(dir,game.rainWorld.options.saveSlot+"-"+game.StoryCharacter.value+".json");
  }
 }
 void SetupLoad(){
  On.PlayerProgression.GetOrInitiateSaveState+=(orig,progress,character,g,setup,death)=>{
   if(pending==null||g==null||g==game||pending.character!=character.value)
    return orig(progress,character,g,setup,death);
   var s=new SaveState(character,progress);
   try{
    s.LoadGame(pending.state,g);
    restoring=g;
    progress.currentSaveState=s;
    return s;
   }catch(Exception ex){
    Logger.LogError(ex);ResetLoad();Note("Quick load failed");
    return orig(progress,character,g,setup,death);
   }
  };
  On.SaveState.GetSaveStateDenToUse+=(orig,s)=>pending!=null&&restoring!=null&&restoring.rainWorld.progression.currentSaveState==s?pending.room:orig(s);
 }
 bool Available(){
  return game.IsStorySession&&game.Players.Count==1&&!game.rainWorld.ExpeditionMode&&game.manager.upcomingProcess==null&&pending==null;
 }
 static string Encode(AbstractPhysicalObject obj){
  if(obj==null)return "0";
  var creature=obj as AbstractCreature;
  return creature==null?obj.ToString():SaveState.AbstractCreatureToStringStoryWorld(creature);
 }
 static string Serialize(SaveState state,Player p){
  var hands=state.playerGrasps;
  var stomach=state.swallowedItems;
  try{
   var held=new System.Collections.Generic.List<string>();
   foreach(var grasp in p.grasps)if(grasp!=null)held.Add(Encode(grasp.grabbed.abstractPhysicalObject));
   state.playerGrasps=held.Count==0?null:held.ToArray();
   state.swallowedItems=new[]{Encode(p.objectInStomach)};
   return state.SaveToString();
  }finally{state.playerGrasps=hands;state.swallowedItems=stomach;}
 }
 void QuickSave(){
  try{
   if(!Available()){Note("Quick save requires single player story mode");return;}
   var p=game.Players[0].realizedCreature as Player;
   if(p==null||p.dead||p.inShortcut||p.room==null||p.room.abstractRoom.gate||p.grabbedBy.Count>0){
    Note("Cannot save here");return;
   }
   var rain=game.world.rainCycle;
   var snap=new Snapshot{room=p.room.abstractRoom.name,character=game.StoryCharacter.value,
    head=p.bodyChunks[0].pos,body=p.bodyChunks[1].pos,food=p.FoodInStomach,quarter=p.playerState.quarterFoodPoints,
    rain=rain.timer,length=rain.cycleLength,state=Serialize(game.GetStorySession.saveState,p)};
   snap.mods=Mods();
   snap.checksum=Digest(snap);
   string file=Slot;
   File.WriteAllText(file+".tmp",JsonUtility.ToJson(snap));
   if(File.Exists(file))File.Replace(file+".tmp",file,ReadSlot(file)==null?file+".bad":file+".bak");else File.Move(file+".tmp",file);
   Note("Quick saved   "+snap.room);
  }catch(Exception e){Logger.LogError(e);Note("Quick save failed");}
 }
 void QuickLoad(){
  try{
   if(!Available()){Note("Quick load unavailable");return;}
   var snap=ReadSlot(Slot);
   bool backup=snap==null;
   if(backup)snap=ReadSlot(Slot+".bak");
   if(snap==null){Note("No valid quick save");return;}
   if(snap.character!=game.StoryCharacter.value||!RainWorld.roomNameToIndex.ContainsKey(snap.room)||
      (!string.IsNullOrEmpty(snap.mods)&&snap.mods!=Mods())){
    Note("Incompatible quick save or changed mods");return;
   }
   full=false;
   Cursor.visible=false;
   pending=snap;
   deadline=Time.realtimeSinceStartup+90;
   game.manager.menuSetup.startGameCondition=ProcessManager.MenuSetup.StoryGameInitCondition.Load;
   game.manager.RequestMainProcessSwitch(ProcessManager.ProcessID.Game);
   Note((backup?"Loading backup   ":"Loading   ")+snap.room);
  }catch(Exception e){ResetLoad();Logger.LogError(e);Note("Quick load failed");}
 }
 static bool Clear(Room room,Vector2 point,float radius){
  if(!(point.x>=radius&&point.y>=radius&&point.x<=room.PixelWidth-radius&&point.y<=room.PixelHeight-radius))return false;
  int x=(int)(point.x/20),y=(int)(point.y/20);
  for(int i=x-1;i<=x+1;i++)for(int j=y-1;j<=y+1;j++){
   if(!room.GetTile(i,j).Solid)continue;
   var nearest=new Vector2(Mathf.Clamp(point.x,i*20,i*20+20),Mathf.Clamp(point.y,j*20,j*20+20));
   if(Vector2.Distance(point,nearest)<radius-.1f)return false;
  }
  return true;
 }
 static bool Place(Room room,Player player,Snapshot snap){
  for(int ring=0;ring<=10;ring++){
   for(int x=-ring;x<=ring;x++)for(int y=-ring;y<=ring;y++){
    if(Math.Max(Math.Abs(x),Math.Abs(y))!=ring)continue;
    var shift=new Vector2(x*4,y*4);
    if(!Clear(room,snap.head+shift,player.bodyChunks[0].rad)||
       !Clear(room,snap.body+shift,player.bodyChunks[1].rad))continue;
    player.bodyChunks[0].HardSetPosition(snap.head+shift);
    player.bodyChunks[1].HardSetPosition(snap.body+shift);
    return true;
   }
  }
  return false;
 }
 void RestorePlayer(RainWorldGame g,Player p){
  if(g!=restoring||pending==null)return;
  var s=pending;ResetLoad();
  if(p.room.abstractRoom.name!=s.room){Note("Could not restore room");return;}
  if(!Place(p.room,p,s)){Note("Blocked position: using room spawn");return;}
  foreach(var chunk in p.bodyChunks)chunk.vel=Vector2.zero;
  p.playerState.foodInStomach=s.food;p.playerState.quarterFoodPoints=s.quarter;
  g.world.rainCycle.cycleLength=s.length;g.world.rainCycle.timer=s.rain;
  Note("Quick loaded   "+s.room+"   "+p.mainBodyChunk.pos+"   food "+s.food+"   rain "+s.rain);
 }
}

using System;
using System.IO;
using UnityEngine;

public partial class Atlas {
 [Serializable] public class Snapshot {
  public string state,room,character;
  public int rain,length,food,quarter;
  public Vector2 head,body;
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
    Logger.LogError(ex);pending=null;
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
   string file=Slot;
   File.WriteAllText(file+".tmp",JsonUtility.ToJson(snap));
   if(File.Exists(file))File.Replace(file+".tmp",file,file+".bak");else File.Move(file+".tmp",file);
   Note("Quick saved   "+snap.room);
  }catch(Exception e){Logger.LogError(e);Note("Quick save failed");}
 }
 void QuickLoad(){
  try{
   if(!Available()||!File.Exists(Slot)){Note("No quick save available");return;}
   var snap=JsonUtility.FromJson<Snapshot>(File.ReadAllText(Slot));
   if(snap.character!=game.StoryCharacter.value||string.IsNullOrEmpty(snap.state)||!RainWorld.roomNameToIndex.ContainsKey(snap.room)){
    Note("Incompatible quick save");return;
   }
   full=false;pending=snap;
   game.manager.menuSetup.startGameCondition=ProcessManager.MenuSetup.StoryGameInitCondition.Load;
   game.manager.RequestMainProcessSwitch(ProcessManager.ProcessID.Game);
   Note("Loading   "+snap.room);
  }catch(Exception e){pending=null;Logger.LogError(e);Note("Quick load failed");}
 }
 void RestorePlayer(RainWorldGame g,Player p){
  if(g!=restoring||pending==null)return;
  var s=pending;pending=null;restoring=null;
  if(p.room.abstractRoom.name!=s.room){Note("Could not restore room");return;}
  p.bodyChunks[0].HardSetPosition(s.head);p.bodyChunks[1].HardSetPosition(s.body);
  foreach(var chunk in p.bodyChunks)chunk.vel=Vector2.zero;
  p.playerState.foodInStomach=s.food;p.playerState.quarterFoodPoints=s.quarter;
  g.world.rainCycle.cycleLength=s.length;g.world.rainCycle.timer=s.rain;
  Note("Quick loaded   "+s.room+"   "+s.head+"   food "+s.food+"   rain "+s.rain);
 }
}

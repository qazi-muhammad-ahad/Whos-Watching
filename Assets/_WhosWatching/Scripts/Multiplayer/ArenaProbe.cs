#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using UnityEngine.AI;
using UnityEngine;
namespace WhosWatching {
 public sealed partial class ArenaProbe : MonoBehaviour {
 public static bool Active {get;private set;}
 string role; ArenaGameplay arena; NetworkPlayer host,client; double deadline,nextSend; int checks; bool done,started;
 [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Install() {
 var args=Environment.GetCommandLineArgs(); int i=Array.IndexOf(args,"-wwArena"); if(i<0 || i+1>=args.Length)return;
 Active=true; new GameObject("Arena acceptance").AddComponent<ArenaProbe>().role=args[i+1];
 }
 public static bool CaptureHud => Active && Environment.GetCommandLineArgs().Contains("-wwHud");
 IEnumerator Capture(string screen) {
     if(!CaptureHud || role!="host")yield break;
     yield return new WaitForEndOfFrame();
     var frame=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
     frame.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0);
     if (frame.GetRawTextureData().All(value=>value==0))
         throw new InvalidOperationException("No rendered frame available for "+screen);
     var path=System.IO.Path.Combine(Application.dataPath,"..","..","..","Logs",
         $"HUD-{TeamLobby.Instance.Mode.Value}-{screen}.png");
     System.IO.File.WriteAllBytes(path,frame.EncodeToPNG());
     Destroy(frame);
 }
 void Start() {
 deadline=Time.realtimeSinceStartupAsDouble+100; NetworkGameManager.Instance.PlayerName=role=="host"?"Test Devil":"Test Ghost"; var args=Environment.GetCommandLineArgs();
 string port=args.Contains("-wwCrateWars") ? "17807" : args.Contains("-wwColorRush") ? "17801" : args.Contains("-wwSnatch") ? "17802" :
     args.Contains("-wwSubmission") ? "17803" : args.Contains("-wwSupply") ? "17804" :
     args.Contains("-wwOwnership") ? "17805" : "17806";
 NetworkGameManager.Instance.StartSession(role=="host",portText:port); }
 void Update() {
 if(done || reloading)return;
 if(Time.realtimeSinceStartupAsDouble>deadline) { Finish(false,"timeout");return; }
 arena=ArenaGameplay.Instance;
 var players=NetworkGameManager.Instance.Gaze.Players.Where(p=>!p.Bot).OrderBy(p=>p.OwnerClientId).ToArray();
 if(players.Length!=2 || !arena || !arena.IsSpawned || (!started && arena.Crates.Count!=6)) return;
 host=players[0]; client=players[1]; var local=players.First(p=>p.IsOwner);
 if(!started) {started=true; local.SetReadyRpc(true); if(role=="host")StartCoroutine(Run());}
 int stage=host.ProbeStage.Value;
 if(stage==95 && role=="client" && arena.DeliveriesA.Value+arena.DeliveriesB.Value>0) {
     Finish(arena.CurrentMap==RequestedMap && TeamLobby.Instance.Balanced,"replicated bot delivery");
     return;
 }
 if(stage==94 && role=="client") {
     Finish(arena.Finished.Value && arena.Carrying(host)<0 && arena.PointsA.Value==0,"replicated reset");
     return;
 }
 if(stage==81 && role=="client" && arena.Finished.Value) {
     Finish(arena.CurrentMap==RequestedMap && TeamLobby.Instance.TeamSize.Value==TeamSize && TeamLobby.Instance.Balanced && arena.FiniteSupply && arena.Unissued==0 && arena.LiveSupply==0 &&
         arena.PointsA.Value==5 && arena.Winner.Value==TeamId.A,"replicated exhaustion and value");
     return;
 }
 if(stage==80 && role=="client" && arena.Finished.Value) {
     Finish(arena.CurrentMap==RequestedMap && TeamLobby.Instance.TeamSize.Value==TeamSize && TeamLobby.Instance.Balanced && TeamLobby.Instance.FixedColors && arena.Winner.Value==TeamId.A && arena.PointsA.Value==1 &&
         arena.DeliveriesA.Value==1,"replicated Color Rush result");
     return;
 }
 if(stage==74 && role=="client" && arena.Carrying(host)==1) {
     Finish(arena.Crates[1].Team==TeamId.A && arena.Carrying(client)<0 && host.SnatchSucceeded.Value,"replicated transfer");
     return;
 }
 if(stage==65 && role=="client" && arena.DeliveriesA.Value==2) {
     Finish(arena.PointsA.Value==8 && arena.PointsB.Value==0 && arena.ValidZone(arena.ActiveZone.Value),"replicated points and deliveries");
     return;
 }
 if(stage==64 && role=="client") {
     Finish(arena.RandomSupply && ActiveCrates()==4 && arena.Crates[0].ExpiresAt>0,"replicated timed supply");
     return;
 }
 if(stage==53 && role=="client" && arena.Carrying(client)==3) {
     Finish(arena.Crates[3].State==CrateState.Carried,"client confirmed carried crate before disconnect");
     return;
 }
 if(stage==90 && role!="host") { Finish(arena.Finished.Value && arena.Winner.Value==TeamId.None,"replicated timeout");return; }
 if(Time.realtimeSinceStartupAsDouble<nextSend)return; nextSend=Time.realtimeSinceStartupAsDouble+0.05;
 if(TeamLobby.Instance.InLobby) local.SetReadyRpc(true);
 if(role=="host" && (stage==92 || stage==93)) { RaceInput(stage); return; }
 Vector3 point=local.transform.position+Vector3.forward*2;
 bool work=false;
 if(stage==60 && arena.Crates.Count>0) point=arena.Crates[0].Position+Vector3.up*0.35f;
 if(stage==50 || stage==51) point=arena.CrateHomes[stage==50 ? 0 : 3]+Vector3.up*0.35f;
 if(stage>=10 && stage<16) point=arena.CrateHomes[stage-10]+Vector3.up*0.35f;
 if(stage>=20 && stage<25) { point=arena.Checkpoints[stage-20].position+Vector3.up*0.6f; work=role=="host"; }
 if(stage==30) {point=arena.Checkpoints[0].position+Vector3.up*0.6f;work=role!="host";}
 if(stage==40 && role=="host")point=client.Chest.position;
 if(stage>=70 && stage<=73) point=role=="host" ? client.Chest.position : host.Chest.position;
 if(stage==72 && role=="host") point=host.Eye.position+Vector3.back;
 var delta=point-local.Eye.position; var rotation=Quaternion.LookRotation(delta);
 float pitch=Mathf.DeltaAngle(0,rotation.eulerAngles.x);
 local.SendTestInput(Vector2.zero,rotation.eulerAngles.y,pitch,true,work,snatch:(stage==71 || stage==72) && role=="host");
 if(stage>=10 && stage<16 && role=="host")local.PickupRpc();
 }
 int ActiveCrates() { int count=0; foreach(var crate in arena.Crates) if(crate.Active) count++; return count; }
 void Check(bool condition,string name) { if(!condition) {Debug.Log($"WW_ARENA_DIAGNOSTIC pos={host.transform.position} work={host.WorkProgress.Value} rate={host.Gaze.Value.Work} carrying={arena.Carrying(host)} stage={host.ProbeStage.Value}");Finish(false,name);throw new Exception("Arena acceptance: "+name);} checks++;Debug.Log("WW_ARENA_CHECK "+name); }
 void Near(NetworkPlayer p,Vector3 point) { p.TestTeleport(new Vector3(point.x,point.y+1.15f,point.z-1.5f)); }
 IEnumerator Ownership() {
     var session=NetworkGameManager.Instance;
     session.Gaze.SetTeam(client,TeamId.A);
     host.ProbeStage.Value=50;
     Near(host,arena.CrateHomes[0]-Vector3.right*0.55f);
     Near(client,arena.CrateHomes[0]+Vector3.right*0.55f);
     yield return new WaitForSeconds(0.8f);
     Vector3 pickup=arena.CrateHomes[0]+Vector3.up*0.35f;
     Check(host.FreshInput && client.FreshInput && arena.CanReach(host,pickup) && arena.CanReach(client,pickup),"two eligible claimants");
     arena.Pickup(host);
     arena.Pickup(client);
     Check(arena.Carrying(host)==0 && arena.Carrying(client)<0,"one winner in the same server tick");
     arena.Respawn(host);
     Check(arena.Crates[0].Available && arena.Carrying(host)<0,"respawn releases owner");
     session.Gaze.SetTeam(client,TeamId.B);
     host.ProbeStage.Value=51;
     Near(client,arena.CrateHomes[3]);
     yield return new WaitForSeconds(0.8f);
     arena.Pickup(client);
     var id=arena.Crates[3].Id;
     Check(arena.Carrying(client)==3,"client claimed before hit");
     var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
     floor.transform.position=new Vector3(50,-0.5f,50);
     floor.transform.localScale=new Vector3(16,1,16);
     host.TestTeleport(new Vector3(50,1.05f,50));
     client.TestTeleport(new Vector3(50,1.05f,51.5f));
     host.ProbeStage.Value=40;
     yield return new WaitForSeconds(1.6f);
     host.PunchRpc();
     yield return new WaitForSeconds(0.5f);
     Check(arena.Carrying(client)<0 && arena.Crates[3].Available && arena.Crates[3].Id==id,"hit releases same crate");
     Near(client,arena.CrateHomes[3]);
     host.ProbeStage.Value=51;
     yield return new WaitForSeconds(0.8f);
     arena.Pickup(client);
     Check(arena.Carrying(client)==3,"client claimed before disconnect");
     host.ProbeStage.Value=53;
     double until=Time.realtimeSinceStartupAsDouble+10;
     while(session.Gaze.Players.Count>1 && Time.realtimeSinceStartupAsDouble<until) yield return null;
     yield return new WaitForFixedUpdate();
     yield return new WaitForFixedUpdate();
     Check(session.Gaze.Players.Count==1 && arena.Crates[3].Available && arena.Crates[3].Id==id && ActiveCrates()==6,"disconnect restores supply");
     Finish(true,"ownership and recovery");
 }
 void SeedSubmission(int index, NetworkPlayer player) {
 var crate=arena.Crates[index];
 Check(crate.TryClaim(player.PlayerKey,player.Team.Value) && crate.TryLock(player.PlayerKey) &&
       crate.TrySubmit(player.PlayerKey),"seed submission "+index);
 arena.Crates[index]=crate;
 }
 IEnumerator Supply() {
     var config=arena.Supply;
     var points=config.Points;
     config.Points=Array.Empty<CrateSpawnLayout.Point>();
     config.ActiveLimit=4; config.PerTeamLimit=2;
     config.RetrySeconds=0.25f; config.WorldSeconds=2; config.DroppedSeconds=1;
     TeamLobby.Instance.Mode.Value=MatchMode.ColorRush;
     arena.ResetRound();
     yield return new WaitForSeconds(0.6f);
     Check(arena.Crates.Count==0,"no invalid fallback on empty map");
     config.Points=points;
     yield return new WaitForSeconds(0.5f);
     Check(ActiveCrates()==4 && arena.Crates.Count==4,"refill respects cap");
     Check(Enumerable.Range(0,4).Count(i=>arena.Crates[i].Team==TeamId.A)==2,"balanced allocation");
     var item=arena.Crates[0];
     var otherId=arena.Crates[1].Id;
     Check(item.ExpiresAt>arena.NetworkManager.ServerTime.Time,"world timer scheduled");
     host.ProbeStage.Value=60;
     host.TestTeleport(item.Position+Vector3.up*1.05f+Vector3.back*0.9f);
     yield return new WaitForSeconds(0.55f);
     arena.Pickup(host);
     Check(arena.Carrying(host)==0,"pickup random item");
     yield return new WaitForSeconds(2.4f);
     Check(arena.Crates[0].Id==item.Id && arena.Crates[0].Held && arena.Crates[0].ExpiresAt==0,"held item survives expiry");
     Check(arena.Crates[1].Id!=otherId && arena.Crates.Count==4,"expired slot uses fresh identity");
     arena.Release(host);
     Check(arena.Crates[0].State==CrateState.Dropped && arena.Crates[0].ExpiresAt>0,"drop starts separate timer");
     config.WorldSeconds=30;
     yield return new WaitForSeconds(1.6f);
     Check(arena.Crates[0].Id!=item.Id && ActiveCrates()==4,"dropped expiration refills once");
     host.ProbeStage.Value=64;
     yield return new WaitForSeconds(1);
     Finish(true,"timed supply");
 }
 IEnumerator Snatch() {
     TeamLobby.Instance.Mode.Value=MatchMode.ColorRush;
     var sight=arena.Sight;
     var limit=arena.Theft;
     Check(sight==SnatchSight.Facing && limit==TheftLimit.RebalanceOnSpawn &&
         Mathf.Approximately(arena.SnatchSeconds,0.8f) && Mathf.Approximately(arena.SnatchRange,2),$"production snatch defaults {sight} {limit} {arena.SnatchSeconds} {arena.SnatchRange}");
     arena.Theft=TheftLimit.Strict;
     arena.ResetRound();
     var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
     floor.transform.position=new Vector3(50,-0.5f,50);
     floor.transform.localScale=new Vector3(16,1,16);
     host.TestTeleport(new Vector3(50,1.05f,50));
     client.TestTeleport(new Vector3(50,1.05f,51.5f));
     host.ProbeStage.Value=70;
     yield return new WaitForSeconds(0.6f);
     var item=arena.Crates[1];
     Check(item.TryClaim(client.PlayerKey,TeamId.B),"opponent carries colored item");
     arena.Crates[1]=item;
     host.ProbeStage.Value=71;
     yield return new WaitForSeconds(1.1f);
     Check(arena.Carrying(client)==1 && host.SnatchProgress.Value==0,"strict color limit");
     host.ProbeStage.Value=72;
     yield return new WaitForSeconds(0.3f);
     arena.Theft=limit;
     yield return new WaitForSeconds(1);
     Check(host.SnatchProgress.Value==0 && arena.Carrying(client)==1,"facing option blocks rear theft");
     var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
     wall.transform.position=new Vector3(50,1.2f,50.75f);
     wall.transform.localScale=new Vector3(3,2.4f,0.1f);
     arena.Sight=SnatchSight.AnyDirection;
     yield return new WaitForSeconds(1);
     Check(host.SnatchProgress.Value==0 && arena.Carrying(client)==1,"solid wall blocks both sight policies");
     Destroy(wall);
     yield return new WaitForSeconds(0.4f);
     Check(host.SnatchProgress.Value>0,"unobstructed rear hold with facing disabled");
     host.ProbeStage.Value=70;
     yield return new WaitForSeconds(1.4f);
     Check(host.SnatchProgress.Value==0 && arena.Carrying(client)==1,"release before completion");
     arena.Sight=sight;
     host.ProbeStage.Value=71;
     yield return new WaitForSeconds(0.35f);
     Check(host.SnatchProgress.Value>0 && arena.Carrying(client)==1,"hold before transfer");
     uint hit=host.HitSequence.Value;
     client.ServerPunch();
     yield return new WaitForSeconds(0.25f);
     Check(host.HitSequence.Value!=hit && arena.Carrying(client)==1 && host.SnatchProgress.Value==0 &&
         host.SnatchReadyAt.Value>arena.NetworkManager.ServerTime.Time,"punch interrupts and starts cooldown");
     host.ProbeStage.Value=70;
     yield return new WaitForSeconds(1);
     host.TestTeleport(new Vector3(50,1.05f,50));
     host.ProbeStage.Value=71;
     yield return new WaitForSeconds(0.4f);
     Check(host.SnatchProgress.Value>0,"new attempt after cooldown");
     host.TestTeleport(new Vector3(50,1.05f,47));
     yield return new WaitForSeconds(0.35f);
     Check(host.SnatchProgress.Value==0 && arena.Carrying(client)==1,"range interrupts");
     host.TestTeleport(new Vector3(50,1.05f,50));
     yield return new WaitForSeconds(2.2f);
     Check(arena.Carrying(host)==1 && arena.Carrying(client)<0 && arena.Crates[1].Id==item.Id &&
         arena.Crates[1].Team==TeamId.A && ActiveCrates()==6,"single atomic transfer and color change");
     Check(host.SnatchSucceeded.Value && host.SnatchReadyAt.Value>arena.NetworkManager.ServerTime.Time,"success cooldown");
     Check(Enumerable.Range(0,6).Count(i=>arena.Crates[i].Team==TeamId.A)==4,"theft permits four to two");
     var removed=arena.Crates[0];
     Check(removed.Team==TeamId.A && removed.TryExpire(),"remove one majority crate");
     arena.Crates[0]=removed;
     yield return new WaitForSeconds(1.3f);
     Check(ActiveCrates()==6 && arena.Crates.Count==6 && arena.Crates[0].Team==TeamId.B &&
         arena.Crates[0].Id!=removed.Id,"refill smaller color under global cap");
     host.ProbeStage.Value=74;
     yield return new WaitForSeconds(1);
     arena.Respawn(host);
     Check(arena.Carrying(host)<0 && arena.Crates[1].Available && arena.Crates[1].Id==item.Id,"respawn releases stolen crate");
     arena.ResetRound();
     Check(host.SnatchReadyAt.Value==0 && host.SnatchProgress.Value==0,"round resets snatch");
     Finish(true,"snatch and interruptions");
 }
 IEnumerator Submission() {
     TeamLobby.Instance.Mode.Value=MatchMode.ColorRush;
     arena.ColorRushPoints=3;
     arena.ResetRound();
     yield return new WaitForSeconds(0.5f);
     int zone=arena.ActiveZone.Value;
     Check(arena.ValidZone(zone) && arena.ZoneEnds.Value>arena.NetworkManager.ServerTime.Time,"initial zone and deadline");
     var item=arena.Crates[0];
     host.ProbeStage.Value=60;
     host.TestTeleport(item.Position+Vector3.up*1.05f+Vector3.back*0.9f);
     yield return new WaitForSeconds(0.6f);
     arena.Pickup(host);
     Check(arena.Carrying(host)==0 && item.Team==TeamId.A,"claimed team crate");
     Near(host,arena.Checkpoints[zone].position);
     host.ProbeStage.Value=20+zone;
     yield return new WaitForSeconds(0.8f);
     Check(arena.Crates[0].LockedZone==zone && host.WorkProgress.Value>0,"hold locks current zone");
     arena.ZoneEnds.Value=arena.NetworkManager.ServerTime.Time;
     yield return new WaitForSeconds(0.4f);
     Check(arena.ActiveZone.Value!=zone && arena.Crates[0].LockedZone==zone,"rotation preserves existing lock");
     yield return new WaitForSeconds(5.5f);
     Check(arena.PointsA.Value==3 && arena.DeliveriesA.Value==1 && arena.Carrying(host)<0,"one team delivery across rotation");
     var neutral=ArenaCrate.Spawn(ulong.MaxValue-1,TeamId.None,host.transform.position,5);
     Check(neutral.TryClaim(host.PlayerKey,TeamId.A),"neutral eligible");
     arena.Crates[0]=neutral;
     yield return new WaitForSeconds(0.5f);
     Check(arena.Crates[0].State==CrateState.Carried && host.WorkProgress.Value==0,"old zone refuses new work");
     zone=arena.ActiveZone.Value;
     Near(host,arena.Checkpoints[zone].position);
     host.ProbeStage.Value=20+zone;
     yield return new WaitForSeconds(0.8f);
     Check(arena.Crates[0].LockedZone==zone,"new active lock");
     host.ProbeStage.Value=0;
     yield return new WaitForSeconds(0.4f);
     Check(arena.Crates[0].State==CrateState.Carried && host.WorkProgress.Value==0,"release cancels progress");
     host.ProbeStage.Value=20+zone;
     yield return new WaitForSeconds(1);
     yield return Capture("delivery");
     yield return new WaitForSeconds(5.5f);
     Check(arena.PointsA.Value==8 && arena.DeliveriesA.Value==2 && arena.DeliveriesB.Value==0,"neutral value awarded once");
     host.ProbeStage.Value=65;
     yield return new WaitForSeconds(1);
     arena.EndsAt.Value=arena.NetworkManager.ServerTime.Time;
     yield return new WaitForSeconds(0.2f);
     Check(arena.Finished.Value && arena.Winner.Value==TeamId.A,"winner by points");
     arena.ResetRound();
     Check(arena.DeliveriesA.Value==0 && arena.PointsA.Value==0 && !arena.Finished.Value,"clear scores on reset");
     Finish(true,"rotating submission");
 }
 int TeamSize => Environment.GetCommandLineArgs().Contains("-wwThree") ? 3 : 2;
 ArenaMapId RequestedMap {
     get {
         var args=Environment.GetCommandLineArgs();
         int index=Array.IndexOf(args,"-wwMap");
         return index<0 ? ArenaMapId.Arena : (ArenaMapId)Enum.Parse(typeof(ArenaMapId),args[index+1]);
     }
 }
 void CheckMap() {
     if(RequestedMap==ArenaMapId.Arena)return;
     var lobby=TeamLobby.Instance;
     Check(!lobby.SelectMap(TeamSize==2 ? ArenaMapId.Skybreak : ArenaMapId.Crossfire),"reject wrong size");
     var original=arena.SpawnA;
     Check(lobby.SelectMap(RequestedMap) && lobby.SelectMap(ArenaMapId.Arena) && arena.SpawnA==original,"restore Arena anchors");
     Check(lobby.SelectMap(RequestedMap) && arena.CurrentMap==RequestedMap,"apply layout");
     var surfaces=arena.LayoutRoot.GetComponentsInChildren<BoxCollider>().Where(b=>b.enabled).ToArray();
     Check(surfaces.Length>0 && surfaces.All(b=>b.GetComponentInChildren<TeamTint>() &&
         b.GetComponentInChildren<MeshRenderer>()),"original prefab art on every surface");
     BotNav.Ensure(arena);
     Check(BotNav.Available,"navigation baked");
     foreach(var point in arena.Supply.Points)
         Check(arena.Supply.TryFloor(point.Position,arena.SpawnA.position,arena.SpawnB.position,arena.Checkpoints,out _),"supported crate "+point.Position);
     var path=new NavMeshPath();
     foreach(var anchor in new[]{arena.SpawnA,arena.SpawnB})
         for(int i=0;i<TeamSize;i++) {
             var start=anchor.position+ArenaGameplay.TeamSpawnOffset(i,anchor.right,anchor.forward);
             Check(Physics.Raycast(start,Vector3.down,1.2f,1) && !Physics.CheckCapsule(start-Vector3.up*.55f,start+Vector3.up*.55f,.4f,1),"safe spawn");
             foreach(var point in arena.Supply.Points.Select(p=>p.Position).Concat(arena.Checkpoints.Select(t=>t.position)))
                 Check(NavMesh.SamplePosition(point,out var hit,.5f,NavMesh.AllAreas) &&
                     NavMesh.CalculatePath(start-Vector3.up,hit.position,NavMesh.AllAreas,path) &&
                     path.status==NavMeshPathStatus.PathComplete,"route "+start+" to "+point);
         }
 }
 IEnumerator CheckFall() {
     if(RequestedMap==ArenaMapId.Arena)yield break;
     uint before=host.RespawnSequence.Value;
     host.TestTeleport(arena.Supply.PlayArea.center+Vector3.forward*(arena.Supply.PlayArea.extents.z+1));
     yield return new WaitForSeconds(2.2f);
     Check(host.RespawnSequence.Value!=before && Vector3.Distance(host.transform.position,arena.SpawnPosition(host))<.6f &&
         arena.Carrying(host)<0,"edge fall returns to team");
 }
 void FillTeams() {
     var lobby=TeamLobby.Instance;
     Check(!lobby.CanStart && !lobby.SelectSize(4) && lobby.SelectSize(TeamSize),"reject incomplete and invalid format");
     CheckMap();
     var bots=BotManager.Instance;
     foreach(var side in new[]{TeamId.A,TeamId.B})
         for(int i=1;i<TeamSize;i++) {
             var bot=bots.AddBot(side);
             Check(bot && bot.Team.Value==side,"fill seat");
             // Keep scripted routes clear while testing real network objects, teams and spawn points.
             bot.GetComponent<BotBrain>().enabled=false;
         }
     Check(lobby.Balanced && !bots.CanAdd(TeamId.A) && !bots.CanAdd(TeamId.B),"balanced at capacity");
     if(TeamSize==3) Check(!lobby.SelectSize(2),"reject overfull shrink");
     var last=NetworkGameManager.Instance.Gaze.Players.Last(p=>p.Bot);
     Check(bots.RemoveBot(last) && !lobby.CanStart,"seat departure blocks start");
     var replacement=bots.AddBot(TeamId.B);
     Check(replacement && lobby.Balanced,"rejoin restores roster");
     replacement.GetComponent<BotBrain>().enabled=false;
 }
 void CheckRoster() {
     var roster=NetworkGameManager.Instance.Gaze.Players;
     Check(TeamLobby.Instance.Balanced && roster.Count==TeamSize*2,"full roster in play");
     foreach(var p in roster) {
         var expected=arena.SpawnPosition(p);
         Check(Vector3.Distance(expected,p.transform.position)<0.65f &&
             roster.All(other=>other==p || Vector3.Distance(expected,arena.SpawnPosition(other))>1),"distinct supported spawn");
     }
     var bot=roster.Last(p=>p.Bot);
     arena.Respawn(bot);
     Check(Vector3.Distance(bot.transform.position,arena.SpawnPosition(bot))<0.1f,"respawn assigned slot");
 }
 IEnumerator CrateWars() {
     var lobby=TeamLobby.Instance;
     Check(lobby.SelectMode(MatchMode.CrateWars),"select Crate Wars");
     FillTeams();
     yield return new WaitForSeconds(0.7f);
     yield return Capture("lobby");
     lobby.StartGame();
     yield return new WaitForSeconds(0.6f);
     CheckRoster();
     yield return CheckFall();
     yield return Capture("play");
     yield return ProfileRound();
     Check(arena.RoundSupply.Value==12 && arena.Unissued==6 && arena.LiveSupply==6,"initial twelve and six live");
     Check(Enumerable.Range(0,6).All(i=>arena.Crates[i].Team==TeamId.None && arena.Crates[i].Points==1+2*(i%3)),"neutral value sequence");
     var first=arena.Crates[0];
     host.ProbeStage.Value=60;
     client.TestTeleport(first.Position+Vector3.up*1.05f+Vector3.back*0.9f);
     yield return new WaitForSeconds(0.6f);
     arena.Pickup(client);
     Check(arena.Carrying(client)==0,"team B pickup");
     var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
     floor.transform.position=new Vector3(50,-0.5f,50);
     floor.transform.localScale=new Vector3(16,1,16);
     host.TestTeleport(new Vector3(50,1.05f,50));
     client.TestTeleport(new Vector3(50,1.05f,51.5f));
     host.ProbeStage.Value=71;
     yield return new WaitForSeconds(1.5f);
     Check(arena.Carrying(host)==0 && arena.Crates[0].Id==first.Id && arena.Crates[0].Team==TeamId.None &&
         arena.Unissued==6 && arena.LiveSupply==6,"neutral theft conserves supply");
     host.ProbeStage.Value=0;
     var points=arena.Supply.Points;
     var bounds=arena.Supply.PlayArea;
     arena.Supply.Points=Array.Empty<CrateSpawnLayout.Point>();
     arena.Supply.PlayArea=new Bounds(Vector3.down*100,Vector3.one);
     arena.Respawn(host);
     Check(arena.Crates[0].State==CrateState.Expired && arena.Unissued==6,"lost item permanently retired");
     arena.Supply.PlayArea=bounds;
     arena.Supply.Points=points;
     arena.Supply.WorldSeconds=2;
     arena.Supply.RetrySeconds=0.25f;
     for(int i=1;i<6;i++) {
         var item=arena.Crates[i];
         Check(item.TryExpire(),"retire first wave");
         arena.Crates[i]=item;
     }
     yield return new WaitForSeconds(0.9f);
     Check(arena.Crates.Count==12 && arena.Unissued==0 && arena.LiveSupply==6 && !arena.Finished.Value,"final wave still playable");
     yield return new WaitForSeconds(2.6f);
     Check(arena.Finished.Value && arena.Winner.Value==TeamId.None && arena.LiveSupply==0 &&
         arena.Crates.Count==12 && Enumerable.Range(0,12).Select(i=>arena.Crates[i].Id).Distinct().Count()==12,"expiry draw without replacement");
     arena.CommonSupply=1;
     arena.CommonValues=new[]{5};
     arena.Supply.WorldSeconds=60;
     lobby.RestartMatch();
     yield return new WaitForSeconds(0.5f);
     Check(arena.Crates.Count==1 && arena.LiveSupply==1 && !arena.Finished.Value && arena.Crates[0].Id!=first.Id,"reset with single fresh crate");
     host.ProbeStage.Value=60;
     host.TestTeleport(arena.Crates[0].Position+Vector3.up*1.05f+Vector3.back*0.9f);
     yield return new WaitForSeconds(0.65f);
     arena.Pickup(host);
     Check(arena.Carrying(host)==0 && !arena.Finished.Value,"team A holds final live crate");
     int zone=arena.ActiveZone.Value;
     Near(host,arena.Checkpoints[zone].position);
     host.ProbeStage.Value=20+zone;
     yield return new WaitForSeconds(1);
     yield return Capture("delivery");
     yield return new WaitForSeconds(5.5f);
     Check(arena.Finished.Value && arena.Winner.Value==TeamId.A && arena.DeliveriesA.Value==1 &&
         arena.PointsA.Value==5 && arena.LiveSupply==0 && arena.Crates.Count==1,"final delivery ends on value");
     yield return Capture("results");
     host.ProbeStage.Value=81;
     yield return new WaitForSeconds(1);
     lobby.ReturnToLobby();
     Check(lobby.InLobby && arena.PointsA.Value==0 && arena.Unissued==1,"return resets ledger");
     Finish(true,"Crate Wars match");
 }
 IEnumerator ColorRush() {
     var lobby=TeamLobby.Instance;
     Check(lobby.ChooseColor(host,3),"custom Arena palette");
     Check(lobby.SelectMode(MatchMode.ColorRush) && !lobby.CanStart,"mode change clears readiness");
     FillTeams();
     Check(lobby.Index(TeamId.A)==0 && lobby.Index(TeamId.B)==1 && !lobby.ChooseColor(host,4) &&
         lobby.Color(TeamId.A).b>lobby.Color(TeamId.A).r && lobby.Color(TeamId.B).r>lobby.Color(TeamId.B).b,"locked Blue and Red");
     yield return new WaitForSeconds(0.7f);
     Check(lobby.CanStart,"both ready again");
     yield return Capture("lobby");
     lobby.StartGame();
     yield return new WaitForSeconds(0.7f);
     CheckRoster();
     yield return CheckFall();
     yield return Capture("play");
     yield return ProfileRound();
     Check(lobby.Playing.Value && !lobby.SelectMode(MatchMode.Arena) && ActiveCrates()==6 && arena.ValidZone(arena.ActiveZone.Value),"start with locked rules");
     var item=arena.Crates[0];
     Check(item.Team==TeamId.A && item.Points==1 && !item.Eligible(TeamId.B),"team ownership and value");
     host.ProbeStage.Value=60;
     client.TestTeleport(item.Position+Vector3.up*1.05f+Vector3.back*0.9f);
     yield return new WaitForSeconds(0.55f);
     arena.Pickup(client);
     Check(arena.Carrying(client)<0,"reject enemy pickup");
     arena.Respawn(client);
     host.TestTeleport(item.Position+Vector3.up*1.05f+Vector3.back*0.9f);
     yield return new WaitForSeconds(0.65f);
     arena.Pickup(host);
     Check(arena.Carrying(host)==0,"matching pickup");
     int zone=arena.ActiveZone.Value;
     Near(host,arena.Checkpoints[zone].position);
     host.ProbeStage.Value=20+zone;
     yield return new WaitForSeconds(1);
     yield return Capture("delivery");
     yield return new WaitForSeconds(5.5f);
     Check(arena.PointsA.Value==1 && arena.DeliveriesA.Value==1 && arena.PointsB.Value==0,"one point for delivery");
     arena.EndsAt.Value=arena.NetworkManager.ServerTime.Time;
     yield return new WaitForSeconds(0.3f);
     Check(arena.Finished.Value && arena.Winner.Value==TeamId.A,"Color Rush winner");
     yield return Capture("results");
     host.ProbeStage.Value=80;
     yield return new WaitForSeconds(1);
     lobby.RestartMatch();
     yield return new WaitForSeconds(0.4f);
     Check(!arena.Finished.Value && arena.PointsA.Value==0 && arena.DeliveriesA.Value==0 && ActiveCrates()==6,"fresh replay");
     arena.EndsAt.Value=arena.NetworkManager.ServerTime.Time;
     yield return new WaitForSeconds(0.3f);
     Check(arena.Finished.Value && arena.Winner.Value==TeamId.None && !arena.Overtime.Value,"draw without overtime");
     lobby.ReturnToLobby();
     Check(lobby.SelectMode(MatchMode.Arena) && lobby.Index(TeamId.A)==3 && !arena.RandomSupply,"restore classic choices");
     Finish(true,"Color Rush match");
 }
 IEnumerator BotRoutes() {
     var lobby=TeamLobby.Instance;
     Check(lobby.SelectMode(Environment.GetCommandLineArgs().Contains("-wwCrateWars") ?
         MatchMode.CrateWars : MatchMode.ColorRush),"set bot mode");
     FillTeams();
     yield return new WaitForSeconds(.8f);
     lobby.StartGame();
     var bots=NetworkGameManager.Instance.Gaze.Players.Where(p=>p.Bot).ToArray();
     var starts=bots.Select(p=>p.transform.position).ToArray();
     var moved=new bool[bots.Length];
     foreach(var bot in bots) bot.GetComponent<BotBrain>().enabled=true;
     for(int sample=0;sample<80;sample++) {
         yield return new WaitForSeconds(.5f);
         for(int i=0;i<bots.Length;i++) {
             var pos=bots[i].transform.position;
             moved[i]|=Vector3.Distance(pos,starts[i])>3;
             if(sample%10==9) Debug.Log($"WW_BOT {i} position={pos} goal={bots[i].GetComponent<BotBrain>().Goal}");
         }
         if(moved.All(v=>v) && arena.DeliveriesA.Value+arena.DeliveriesB.Value>=2) break;
     }
     Check(moved.All(v=>v),"all bots left spawn");
     Check(arena.DeliveriesA.Value+arena.DeliveriesB.Value>=2,"live bots delivered twice without scripted movement");
     host.ProbeStage.Value=95;
     yield return new WaitForSeconds(.8f);
     Finish(true,"bot routes");
 }
 IEnumerator Run() {
 double readyDeadline=Time.realtimeSinceStartupAsDouble+8;
 while(Time.realtimeSinceStartupAsDouble<readyDeadline &&
     (host.DisplayName.Value.ToString()!="Test Devil" || client.DisplayName.Value.ToString()!="Test Ghost" || !TeamLobby.Instance.CanStart))
     yield return null;
 Check(host.DisplayName.Value.ToString()=="Test Devil" && client.DisplayName.Value.ToString()=="Test Ghost","replicated player names");
 if(Environment.GetCommandLineArgs().Contains("-wwBotRoutes")) {yield return BotRoutes(); yield break;}
 if(Environment.GetCommandLineArgs().Contains("-wwIntegration")) {yield return Integration(); yield break;}
 if(Environment.GetCommandLineArgs().Contains("-wwCrateWars")) {yield return CrateWars(); yield break;}
 if(Environment.GetCommandLineArgs().Contains("-wwColorRush")) {yield return ColorRush(); yield break;}
 Check(TeamLobby.Instance.CanStart,"ready lobby"); TeamLobby.Instance.StartGame(); yield return new WaitForSeconds(0.8f);
 Check(Vector3.Distance(host.transform.position,arena.SpawnPosition(host))<0.5f && Vector3.Distance(client.transform.position,arena.SpawnPosition(client))<0.5f,"both base spawns");
 Check(ActiveCrates()==6 && !arena.FinalUnlocked(TeamId.A),"six crates / final locked");
 if(Environment.GetCommandLineArgs().Contains("-wwOwnership")) {yield return Ownership(); yield break;}
 if(Environment.GetCommandLineArgs().Contains("-wwSnatch")) {yield return Snatch(); yield break;}
 if(Environment.GetCommandLineArgs().Contains("-wwSubmission")) {yield return Submission(); yield break;}
 if(Environment.GetCommandLineArgs().Contains("-wwSupply")) {yield return Supply(); yield break;}
 var initialIds=Enumerable.Range(0,arena.Crates.Count).Select(i=>arena.Crates[i].Id).ToArray();
 Check(initialIds.All(id=>id!=0) && initialIds.Distinct().Count()==6,"unique supply identities");
 Check(Math.Abs(arena.EndsAt.Value-arena.NetworkManager.ServerTime.Time-299)<2,"five minute timer");
 Near(host,arena.CrateHomes[0]); host.ProbeStage.Value=10; yield return new WaitForSeconds(0.8f);
 Check(arena.Carrying(host)>=0,"pickup");
 int slot=arena.Carrying(host);
 arena.Pickup(host);
 Check(Enumerable.Range(0,arena.Crates.Count).Count(i=>arena.Crates[i].Carrier==host.PlayerKey)==1,"duplicate pickup rejected");
 host.ProbeStage.Value=0;
 host.ServerReturnCrate();
 Check(arena.Carrying(host)<0 && arena.Crates[slot].State==CrateState.Dropped &&
       arena.Crates[slot].Id==initialIds[slot],"manual return preserves identity");
 host.ProbeStage.Value=10; yield return new WaitForSeconds(0.7f);
 Check(arena.Carrying(host)==slot,"returned crate can be picked up");
 Near(host,arena.Checkpoints[4].position); host.ProbeStage.Value=24; yield return new WaitForSeconds(0.7f);
 Check(!arena.Completed[4] && host.WorkProgress.Value==0,"cannot skip team checkpoints");
 Near(host,arena.Checkpoints[0].position); host.ProbeStage.Value=20; yield return new WaitForSeconds(6.5f);
 Check(arena.Completed[0] && ActiveCrates()==5,"placement consumes exactly one");
 arena.Respawn(host); Near(client,arena.Checkpoints[0].position); host.ProbeStage.Value=30; yield return new WaitForSeconds(8.5f);
 Check(!arena.Completed[0] && ActiveCrates()==6,"sabotage replenishes exactly one");
 Check(arena.Crates[slot].Id!=initialIds[slot],"sabotage creates a new identity");
 arena.Respawn(client); Near(host,arena.CrateHomes[0]); host.ProbeStage.Value=10; yield return new WaitForSeconds(0.7f);
 uint before=host.RespawnSequence.Value; host.TestTeleport(new Vector3(0,-9,0)); host.ProbeStage.Value=0; yield return new WaitForSeconds(0.8f);
 Check(host.RespawnSequence.Value>before && arena.Carrying(host)<0 && ActiveCrates()==6,"fall respawns and returns crate");
 // Isolated collision pad lets knockback distance be measured without arena walls.
 var floor=GameObject.CreatePrimitive(PrimitiveType.Cube); floor.transform.position=new Vector3(50,-0.5f,50); floor.transform.localScale=new Vector3(16,1,16);
 host.TestTeleport(new Vector3(50,1.05f,50)); client.TestTeleport(new Vector3(50,1.05f,51.5f)); host.ProbeStage.Value=40;
 yield return new WaitForSeconds(1.5f); var start=client.transform.position; uint hits=client.HitSequence.Value;
 host.PunchRpc(); host.PunchRpc(); yield return new WaitForSeconds(0.5f);
 Check(client.HitSequence.Value==hits+1 && Vector3.Distance(start,client.transform.position)>0.4f,"punch knockback and cooldown");
 arena.Respawn(client);
 for(int i=0;i<2;i++) {
 Near(host,arena.CrateHomes[i]); host.ProbeStage.Value=10+i; yield return new WaitForSeconds(0.7f);
 Check(arena.Carrying(host)>=0,"refill pickup "+i);
 Near(host,arena.Checkpoints[i].position); host.ProbeStage.Value=20+i; yield return new WaitForSeconds(6.5f);
 Check(arena.Completed[i],"team checkpoint "+i);
 }
 Check(arena.FinalUnlocked(TeamId.A),"final unlock");
 Near(host,arena.CrateHomes[2]);host.ProbeStage.Value=12;yield return new WaitForSeconds(0.7f);
 Near(host,arena.Checkpoints[4].position);host.ProbeStage.Value=24;yield return new WaitForSeconds(6.5f);
 Check(arena.Finished.Value && arena.Winner.Value==TeamId.A && !TeamLobby.GameplayAllowed,"final delivery wins and freezes round");
 TeamLobby.Instance.ReturnToLobby();host.Ready.Value=true;client.Ready.Value=true;TeamLobby.Instance.StartGame();host.ProbeStage.Value=0;
 Check(ActiveCrates()==6 && !arena.Finished.Value,"new round reset");
 // Seed a mid-round score, then exercise the real deadline transition.
 arena.Completed[0]=true;
 SeedSubmission(0,host);
 arena.EndsAt.Value=arena.NetworkManager.ServerTime.Time+0.5;yield return new WaitForSeconds(1);
 Check(arena.Finished.Value && arena.Winner.Value==TeamId.A && !arena.Overtime.Value,"regulation leader wins");
 TeamLobby.Instance.ReturnToLobby();host.Ready.Value=true;client.Ready.Value=true;TeamLobby.Instance.StartGame();
 arena.Completed[0]=true;arena.Completed[2]=true;
 SeedSubmission(0,host);
 SeedSubmission(3,client);
 arena.EndsAt.Value=arena.NetworkManager.ServerTime.Time+0.5;yield return new WaitForSeconds(1);
 Check(arena.Overtime.Value && !arena.Finished.Value,"one-one tie enters overtime");
 Near(client,arena.Checkpoints[0].position);host.ProbeStage.Value=30;yield return new WaitForSeconds(8.5f);
 Check(arena.Finished.Value && arena.Winner.Value==TeamId.B && !arena.Completed[0],"overtime sabotage wins");
 TeamLobby.Instance.ReturnToLobby();host.Ready.Value=true;client.Ready.Value=true;TeamLobby.Instance.StartGame();host.ProbeStage.Value=0;
 arena.EndsAt.Value=arena.NetworkManager.ServerTime.Time+0.5;yield return new WaitForSeconds(1);
 Check(arena.Overtime.Value && !arena.Finished.Value,"tied regulation starts overtime");
 Check(arena.EndsAt.Value-arena.NetworkManager.ServerTime.Time>178,"three minute overtime");
 arena.EndsAt.Value=arena.NetworkManager.ServerTime.Time+0.5;yield return new WaitForSeconds(1);
 Check(arena.Finished.Value && arena.Winner.Value==TeamId.None,"overtime timeout draw");host.ProbeStage.Value=90;
 yield return new WaitForSeconds(0.7f);Finish(true,"all server checks");
 }
 void Finish(bool passed,string reason) { if(done)return;done=true;Debug.Log($"WW_ARENA {(passed?"PASS":"FAIL")} checks={checks} reason={reason}");Application.Quit(passed?0:2); }
 }
}
#endif






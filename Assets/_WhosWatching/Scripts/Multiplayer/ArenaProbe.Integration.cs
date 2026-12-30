#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WhosWatching
{
    public sealed partial class ArenaProbe
    {
        bool reloading;
        NetworkPlayer rival;
        int workZone;

        void RaceInput(int stage)
        {
            if (stage == 92)
            {
                host.SendTestInput(Vector2.zero, 0, 0, snatch:true);
                rival.SendTestInput(Vector2.zero, 0, 0, snatch:true);
                return;
            }
            foreach (var actor in new[] { host, rival })
            {
                var rotation = Quaternion.LookRotation(arena.Checkpoints[workZone].position + Vector3.up*.6f - actor.Eye.position);
                actor.SendTestInput(Vector2.zero,rotation.eulerAngles.y,Mathf.DeltaAngle(0,rotation.eulerAngles.x),work:true);
            }
        }

        void Give(int slot, NetworkPlayer actor)
        {
            var item = arena.Crates[slot];
            Check(item.TryClaim(actor.PlayerKey,actor.Team.Value),"claim for "+actor.PlayerKey);
            arena.Crates[slot]=item;
        }

        IEnumerator Integration()
        {
            var lobby=TeamLobby.Instance;
            Check(lobby.SelectMode(MatchMode.CrateWars),"finite race fixture");
            FillTeams();
            yield return new WaitForSeconds(.8f);
            lobby.StartGame();
            yield return new WaitForSeconds(.6f);
            Check(lobby.Playing.Value && arena.LiveSupply==6,"race begins");
            rival=NetworkGameManager.Instance.Gaze.Players.First(p=>p.Bot && p.Team.Value==TeamId.A);
            var centre=arena.Checkpoints[4].position+Vector3.up*1.05f;
            host.TestTeleport(centre-Vector3.right*.55f);
            rival.TestTeleport(centre+Vector3.right*.55f);
            client.TestTeleport(centre+Vector3.forward*1.5f);
            Give(0,client);
            ulong id=arena.Crates[0].Id;
            host.ProbeStage.Value=92;
            yield return new WaitForSeconds(.48f);
            Check(host.SnatchProgress.Value>0 && rival.SnatchProgress.Value>0,"two simultaneous attempts");
            yield return new WaitForSeconds(.6f);
            host.ProbeStage.Value=0;
            Check((arena.Carrying(host)==0 ^ arena.Carrying(rival)==0) && arena.Carrying(client)<0 &&
                arena.Crates[0].Id==id && arena.LiveSupply==6 && arena.Unissued==6,"one winner with conserved supply");

            lobby.RestartMatch();
            yield return new WaitForSeconds(.45f);
            workZone=arena.ActiveZone.Value;
            var pad=arena.Checkpoints[workZone].position;
            Near(host,pad-Vector3.right*.55f);
            Near(rival,pad+Vector3.right*.55f);
            Give(0,host);
            Give(1,rival);
            host.ProbeStage.Value=93;
            yield return new WaitForSeconds(.65f);
            Check(arena.Crates[0].LockedZone==workZone && arena.Crates[1].LockedZone==workZone,"parallel locks");
            yield return new WaitForSeconds(5.8f);
            host.ProbeStage.Value=0;
            var submitted=arena.Crates[0];
            Check(arena.DeliveriesA.Value==2 && arena.PointsA.Value==4 && arena.LiveSupply==6,"two submissions score once each");
            Check(!submitted.TrySubmit(host.PlayerKey) && !submitted.TryClaim(client.PlayerKey,TeamId.B) &&
                !submitted.TryTransfer(submitted.Id,host.PlayerKey,TeamId.A,client.PlayerKey,TeamId.B),"submitted identity terminal");
            var due=ArenaCrate.Spawn(arena.Crates[2].Id,TeamId.None,pad+Vector3.right,5,arena.NetworkManager.ServerTime.Time+.15);
            arena.Crates[2]=due;
            yield return new WaitForSeconds(.4f);
            Check(arena.Crates[2].State==CrateState.Expired && arena.PointsA.Value==4,"near-zone expiry awards nothing");
            Give(3,host);
            host.ProbeStage.Value=93;
            yield return new WaitForSeconds(.6f);
            Check(arena.Crates[3].LockedZone==workZone,"pending work before restart");
            host.ProbeStage.Value=0;
            lobby.RestartMatch();
            Check(arena.Carrying(host)<0 && !host.Working.Value && host.WorkProgress.Value==0 &&
                arena.DeliveriesA.Value==0 && arena.PointsA.Value==0 && arena.Unissued==12,"restart clears pending work");
            yield return new WaitForSeconds(.5f);
            Give(0,host);
            arena.EndsAt.Value=arena.NetworkManager.ServerTime.Time;
            yield return new WaitForSeconds(.3f);
            Check(arena.Finished.Value && arena.Carrying(host)<0 && arena.Winner.Value==TeamId.None,"timeout detaches carrier");
            host.ProbeStage.Value=94;
            yield return new WaitForSeconds(1);
            reloading=true;
            var scene=SceneManager.GetActiveScene().buildIndex;
            var session=NetworkGameManager.Instance;
            session.Stop();
            yield return new WaitForSeconds(1);
            DontDestroyOnLoad(gameObject);
            yield return SceneManager.LoadSceneAsync(scene);
            yield return null;
            arena=ArenaGameplay.Instance;
            Check(arena && !arena.IsSpawned && arena.CurrentMap==ArenaMapId.Arena &&
                arena.Crates.Count==0 && arena.PointsA.Value==0 && !TeamLobby.Instance.Playing.Value &&
                !NetworkGameManager.Instance.Network.IsListening,"scene reload clean");
            Finish(true,"integration and scene reload");
        }

        IEnumerator ProfileRound()
        {
            if (!System.Environment.GetCommandLineArgs().Contains("-wwProfile")) yield break;
            var times=new List<float>(4096);
            double start=Time.realtimeSinceStartupAsDouble;
            while (Time.realtimeSinceStartupAsDouble-start<10)
            {
                yield return null;
                times.Add(Time.unscaledDeltaTime*1000);
            }
            times.Sort();
            Debug.Log($"WW_PROFILE frames={times.Count} meanMs={times.Average():F2} p95Ms={times[(times.Count-1)*95/100]:F2} maxMs={times.Last():F2} allocatedMB={UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()/1048576}");
        }
    }
}
#endif

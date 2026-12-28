using System.Numerics;
using System.Runtime.InteropServices;
using ZanFocus;
enum ConditionFlag { Casting }
enum ActionType { Action }
struct NativeObject {}
record Effect(uint StatusId,uint SourceId=999,float RemainingTime=3);
class IPlayerCharacter(uint id,float x,params Effect[] buffs)
{
    public uint EntityId=>id;
    public ulong GameObjectId=>id;
    public nint Address=>MissingAddress?0:(nint)id;
    public bool MissingAddress;
    public Vector3 Position=>new(x,0,0);
    public bool IsDead=false,IsTargetable=true,FailCastRead;
    public bool IsCasting { get => FailCastRead ? throw new InvalidOperationException("cast read") : casting; set => casting=value; }
    private bool casting;
    public uint CurrentHp=100,MaxHp=100;
    public Effect[] StatusList=buffs;
}
class Table {
    public IPlayerCharacter[] PlayerObjects=[];
    public bool Lost=false;
    public IPlayerCharacter? SearchById(ulong id)=>Lost?null:PlayerObjects.FirstOrDefault(p=>p.GameObjectId==id);
}
unsafe struct ActionManager {
    public static ActionManager* ptr;
    public static ActionManager* Instance()=>ptr;
    public static bool CanUseActionOnTarget(uint id,NativeObject* p)=>id is 29537 or 43248 && (nint)p!=99;
    public static int GetActionInRangeOrLoS(uint id,NativeObject* me,NativeObject* p)=>(nint)p==98?1:0;
    public bool ActionQueued;
    public float AnimationLock,CastTimeElapsed,CastTimeTotal;
    public uint CastActionId,QueuedActionId;
    public ulong blocked,used,smote;
    public ushort LastUsedActionSequence,LastHandledActionSequence;
    public bool cooldown, reject, lbMissing;
    public bool IsRecastTimerActive(ActionType t,uint id) {
        if(id==29537) { lbRecasts++; return !lbMissing; }
        smiteRecasts++; return cooldown;
    }
    public int calls,smiteAttempts,smiteRecasts,lbRecasts,smiteStatuses;
    public uint GetActionStatus(ActionType t,uint id,ulong target){
        if(id==43248)smiteStatuses++;
        return target==blocked || blocked==999?1u:0;
    }
    public bool UseAction(ActionType t,uint id,ulong target){
        if(id==43248)smiteAttempts++;
        if(reject) return false;
        LastUsedActionSequence++;
        if(id==43248){ if(smote!=0) throw new Exception("duplicate");smote=target; return true; }
        if(id!=29537)throw new Exception();
        calls++;used=target;return true;
    }
}
class Client {public uint TerritoryType=1;}
class Cfg {public bool Enabled=true,SmiteAfter=true,Anchors=true,Exclude=true,Logging=true; public int Minimum=2;}
class Log {
    public readonly List<string> Lines=[];
    public bool Fail;
    public void Information(string s) {
        if(Fail) throw new IOException("simulated log failure");
        Lines.Add(s);
    }
}
partial class Run {
    readonly Client client=new();
    const uint LB=29537;
    readonly Cfg cfg=new();
    readonly Table objects=new();
    readonly Enemy[] pool=new Enemy[128];
    readonly Dictionary<ConditionFlag,bool> flags=new(){{ConditionFlag.Casting,false}};
    readonly Dispatch fire=new();
    readonly Log log=new();
    long next,lastSend,checkAt;
    bool conflict=false,accepted,other=false;
    int lastMarks,lastTotal;
    string status="";
    Action? beforeFinalCheck;
    bool Blocked() { beforeFinalCheck?.Invoke(); return other; }
    static unsafe void Main(){
        ActionManager am=default;
        ActionManager.ptr=&am;
        var me=new IPlayerCharacter(999,0);
        var mark=new Effect(3202);
        var set=new IPlayerCharacter[]{new(1,1,mark),new(2,2,mark),new(3,11,mark),new(4,16),new(5,21,mark),new(6,20,mark),new(7,19,new Effect(3202,10)),new(99,10,mark),new(10,9,mark){IsDead=true},new(11,7,mark,new Effect(3039)),new(12,11,mark){IsTargetable=false}};
        int count=0;
        void Check(ulong id,Action<Run>? setup=null){
            var r=new Run(); r.objects.PlayerObjects=set;
            *ActionManager.ptr=default;
            me.StatusList=[];me.IsCasting=false;
            setup?.Invoke(r);
            r.Scan(me,5000);
            r.Scan(me,5100);
            if(ActionManager.ptr->used!=id||ActionManager.ptr->calls!=(id==0?0:1))
                throw new Exception($"case {count}: expected {id} got {ActionManager.ptr->used} {r.status}");
            count++;
        }
        Check(4);Check(6,r=>r.cfg.Anchors=false);
        Check(6,r=>ActionManager.ptr->blocked=4);
        Check(0,r=>ActionManager.ptr->blocked=999);
        Check(0,r=>r.other=true);Check(0,r=>r.conflict=true);
        Check(0,r=>r.objects.Lost=true);
        Check(0,r=>me.StatusList=[new(3054)]);
        Check(0,r=>r.flags[ConditionFlag.Casting]=true);
        Check(0,r=>ActionManager.ptr->ActionQueued=true);
        Check(0,r=>ActionManager.ptr->AnimationLock=.14f);
        Check(4,r=>{me.IsCasting=true;ActionManager.ptr->CastActionId=29530;});
        Check(0,r=>r.cfg.Minimum=4);
        Check(0,r=>r.objects.PlayerObjects=[new(98,15,mark),new(15,10,new Effect(3202,999,0))]);
        void FollowCheck(ulong expected,Action<Run>? before=null,Action<Run>? after=null)
        {
            var r=new Run();r.objects.PlayerObjects=set;
            *ActionManager.ptr=default;me.StatusList=[];me.IsCasting=false;
            set[0].CurrentHp=1; set[3].CurrentHp=40;set[4].CurrentHp=10;set[5].CurrentHp=15;
            before?.Invoke(r);
            r.Scan(me,5000);
            r.Follow(me,5050);
            if(ActionManager.ptr->smote!=0)throw new Exception("missing response");
            ActionManager.ptr->LastHandledActionSequence=ActionManager.ptr->LastUsedActionSequence;
            ActionManager.ptr->AnimationLock=.3f;
            r.Follow(me,5200);
            if(ActionManager.ptr->smote!=0)throw new Exception("animation lock");
            ActionManager.ptr->AnimationLock=0;
            after?.Invoke(r);
            r.Follow(me,5400);
            r.Follow(me,5700);
            if(ActionManager.ptr->smote!=expected) throw new Exception($"smite case {count} expected={expected} got={ActionManager.ptr->smote}");
            count++;
        }
        FollowCheck(5);
        FollowCheck(0,r=>r.cfg.SmiteAfter=false);
        FollowCheck(0,r=>ActionManager.ptr->reject=true);
        FollowCheck(0,after:r=>ActionManager.ptr->LastUsedActionSequence++);
        FollowCheck(0,after:r=>ActionManager.ptr->cooldown=true);
        FollowCheck(0,after:r=>ActionManager.ptr->lbMissing=true);
        FollowCheck(0,after:r=>ActionManager.ptr->ActionQueued=true);
        FollowCheck(0,after:r=>r.flags[ConditionFlag.Casting]=true);
        FollowCheck(0,after:r=>r.client.TerritoryType=7);
        FollowCheck(0,after:r=>r.cfg.SmiteAfter=false);
        FollowCheck(0,after:r=>r.lastSend=2000);
        FollowCheck(0,after:r=>r.other=true);
        FollowCheck(0,after:r=>me.StatusList=[new(3054)]);
        FollowCheck(0,after:r=>r.objects.Lost=true);
        FollowCheck(6,after:r=>ActionManager.ptr->blocked=5);
        FollowCheck(6,after:r=>set[4].CurrentHp=0);
        FollowCheck(6,after:r=>set[4].StatusList=[new(2413)]);
        Console.WriteLine($"PASS {count} scenarios, real Scan body, simulated game services");
        CheckDiagnostics();
        CheckSmite();
    }

    static unsafe void CheckDiagnostics()
    {
        int checks=0;
        void Require(bool ok,string test) {
            if(!ok) throw new Exception("Diagnostic check: "+test);
            checks++;
        }
        var self=new IPlayerCharacter(999,0);
        var mark=new Effect(3202);
        var pair=new IPlayerCharacter[]{new(1,1,mark),new(2,2,mark)};
        Run Start() {
            *ActionManager.ptr=default;
            var r=new Run();
            r.objects.PlayerObjects=pair;
            r.flags[ConditionFlag.Casting]=true;
            self.IsCasting=self.FailCastRead=false;
            self.StatusList=[];
            return r;
        }

        // A single 35ms gate between two regular 750ms logs must be observable.
        var a=Start();
        a.objects.PlayerObjects=[pair[0]];
        a.Scan(self,4000);
        a.objects.PlayerObjects=pair;
        a.Scan(self,4035);
        Require(a.log.Lines.Count==2 && a.log.Lines[1].Contains("cast=start"),"short start");
        a.flags[ConditionFlag.Casting]=false;
        a.Scan(self,4070);
        Require(a.log.Lines[2].Contains("cast=end exit=ready observedMs=35") &&
            a.log.Lines[2].Contains("actorIdleSamples=1 castOnlySamples=1 idleOnlySamples=1 firstIdleOnlyMs=0"),"short end");
        Require(a.log.Lines[3].Contains("submitted=True") && a.log.Lines[3].Contains("before=0 after=1") &&
            ActionManager.ptr->calls==1 && a.next==4100,"submit and follow timing");

        // Reproduce a sustained casting flag followed by a lost pair, with no action.
        var b=Start();
        b.Scan(self,5000);
        self.IsCasting=true;
        ActionManager.ptr->CastActionId=29530;
        ActionManager.ptr->CastTimeElapsed=.5f;
        ActionManager.ptr->CastTimeTotal=1.2f;
        b.Scan(self,5035);
        b.Scan(self,5300);
        Require(b.log.Lines.Last().Contains("cast=change") && b.log.Lines.Last().Contains("actorCast=True castId=29530"),"actor transition");
        b.objects.PlayerObjects=[..pair,new(3,3,mark),new(4,4,mark)];
        b.Scan(self,6006);
        b.objects.PlayerObjects=[pair[0]];
        b.Scan(self,6995);
        string end=b.log.Lines.Last();
        Require(end.Contains("cast=end exit=below-min") && end.Contains("peak=4") &&
            end.Contains("best=1") && end.Contains("samples=4") && !b.trace.Tracking && ActionManager.ptr->calls==0,"threshold loss");
        b.Scan(self,7030);
        Require(b.log.Lines.Last()==end,"one end per interval");

        var c=Start();
        self.StatusList=[new(3054)];
        c.Scan(self,5000);
        self.StatusList=[];
        ActionManager.ptr->ActionQueued=true;
        c.Scan(self,5035);
        ActionManager.ptr->ActionQueued=false;
        ActionManager.ptr->AnimationLock=.1f;
        c.Scan(self,5070);
        ActionManager.ptr->AnimationLock=0;
        ActionManager.ptr->blocked=999;
        c.Scan(self,5105);
        c.objects.PlayerObjects=[];
        c.Scan(self,5140);
        Require(c.log.Lines.Last().Contains("exit=no-marks") && c.log.Lines.Last().Contains("castOnlySamples=0 idleOnlySamples=0") &&
            c.log.Lines.Last().Contains("guardSamples=1 queuedSamples=1 lockSamples=1 statusSamples=1") &&
            !c.trace.Tracking && ActionManager.ptr->calls==0,"guard, queue, lock, status are not cast-only");
        c.objects.PlayerObjects=pair;
        c.Scan(self,5200);
        c.EndDiagnostic(5250,"inactive");
        Require(!c.trace.Tracking && c.log.Lines.Last().Contains("exit=inactive"),"reset");

        foreach(bool logging in new[]{true,false})
        {
            var r=Start();
            r.cfg.Logging=logging;
            for(int i=0;i<100;i++) r.Scan(self,5000+i*35);
            Require(r.log.Lines.Count==(logging?5:0) && ActionManager.ptr->calls==0,"bounded log cadence");
            r.flags[ConditionFlag.Casting]=false;
            ActionManager.ptr->reject=true;
            r.Scan(self,8500);
            Require(!r.accepted && r.fire.Waiting(8799) && !r.fire.Waiting(8800) &&
                (logging?r.log.Lines.Last().Contains("submitted=False"):r.log.Lines.Count==0),"rejected request");
        }
        var failed=Start();
        failed.log.Fail=true;
        failed.Scan(self,5000);
        failed.flags[ConditionFlag.Casting]=false;
        failed.Scan(self,5035);
        Require(failed.accepted && ActionManager.ptr->calls==1,"log failure cannot prevent submission");
        var unavailable=Start();
        self.FailCastRead=true;
        unavailable.flags[ConditionFlag.Casting]=false;
        unavailable.Scan(self,5000);
        Require(unavailable.accepted && ActionManager.ptr->calls==1 && unavailable.log.Lines.Count==0,"unavailable diagnostic input");
        var d=Start();
        d.flags[ConditionFlag.Casting]=false;
        d.objects.Lost=true;
        d.Scan(self,5000);
        Require(d.log.Lines.Single().Contains("outcome=target-lost") && ActionManager.ptr->calls==0,"lost final target");
        Console.WriteLine($"PASS {checks} diagnostic checks with the real Scan body");
    }
}

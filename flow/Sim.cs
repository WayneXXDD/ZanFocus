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
    public nint Address=>(nint)id;
    public Vector3 Position=>new(x,0,0);
    public bool IsDead=false,IsTargetable=true,IsCasting=false;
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
    public uint CastActionId;
    public ulong blocked,used,smote;
    public ushort LastUsedActionSequence,LastHandledActionSequence;
    public bool cooldown, reject, lbMissing;
    public bool IsRecastTimerActive(ActionType t,uint id)=>id==29537?!lbMissing:cooldown;
    public int calls;
    public uint GetActionStatus(ActionType t,uint id,ulong target)=>target==blocked || blocked==999?1u:0;
    public bool UseAction(ActionType t,uint id,ulong target){
        if(reject) return false;
        LastUsedActionSequence++;
        if(id==43248){ if(smote!=0) throw new Exception("duplicate");smote=target; return true; }
        if(id!=29537)throw new Exception();
        calls++;used=target;return true;
    }
}
class Client {public uint TerritoryType=1;}
class Cfg {public bool Enabled=true,SmiteAfter=true,Anchors=true,Exclude=true,Logging=true; public int Minimum=2;}
class Log { public void Information(string s) {} }
partial class Run {
    readonly Client client=new();
    const uint LB=29537;
    readonly Cfg cfg=new();
    readonly Table objects=new();
    readonly Enemy[] pool=new Enemy[128];
    readonly Dictionary<ConditionFlag,bool> flags=new(){{ConditionFlag.Casting,false}};
    readonly Dispatch fire=new();
    readonly Log log=new();
    long next,logAt,lastSend,checkAt;
    bool conflict=false,accepted,other=false;
    int lastMarks,lastTotal;
    string status="";
    bool Blocked()=>other;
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
    }
}

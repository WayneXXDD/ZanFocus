using System.Numerics;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using ZanFocus;

int checks=0;
void Test(bool ok,string what) { if(!ok) throw new Exception(what); checks++; }
Enemy E(ulong id,float x,bool own=true,bool reachable=true,bool protect=false)=>new(id,new(x,0,0),own,protect,reachable);
Choice Pick(Enemy[] a,bool anchor=true,bool exclude=true)=>Selector.Find(a,Vector3.Zero,anchor,exclude);
Enemy[] twoGroups=[E(1,1),E(2,2),E(3,12),E(4,14),E(5,18),E(6,19)];
var win=Pick(twoGroups);
Test(win.Id==4 && win.Marks==4,"four farther marks beat near two");
Test(Pick(twoGroups.Reverse().ToArray())==win,"reverse");
Test(Pick([E(1,5),E(2,10,false),E(3,15)]).Id==2,"neutral center");
Test(Pick([E(1,5),E(2,10,false),E(3,15)],false).Marks==1,"anchors disabled");
Test(Pick([E(1,5),E(2,10,false),E(3,15)]).Marks==2,"anchor not counted");
Test(Pick([E(1,19),E(2,24,true,false),E(3,24.01f,true,false)]).Marks==2,"edge overlap");
Test(Pick([E(1,3,true,false),E(2,5)]).Id==2,"blocked center");
Test(Pick([E(1,1,true,true,true),E(2,3)]).Marks==1,"protected");
Test(Pick([E(1,1,true,true,true),E(2,3)],true,false).Marks==2,"include protected");
Test(Pick([E(1,1,false),E(2,2)]).Id==2,"marked tie");
Test(Pick([E(9,-3),E(7,3)]).Id==7,"stable tie");
Test(Pick([E(1,float.NaN),E(2,float.PositiveInfinity)])==default,"invalid geometry");
Test(Pick([])==default && Pick([E(1,3,false)])==default,"none");
Test(Selector.Own(3202,7,7,1)&&!Selector.Own(3202,8,7,1)&&!Selector.Own(3202,7,7,0)&&!Selector.Own(1,7,7,2),"owner");
Test(!Selector.Protected(3054)&&Selector.Protected(3039)&&Selector.Protected(2413),"guard vs protected");
Test(Selector.OtherOff("""{"ModuleEnabled":{"SamuraiZantetsuken":false}}""") &&
    !Selector.OtherOff("""{"ModuleEnabled":{"SamuraiZantetsuken":true}}""") && !Selector.OtherOff("{}"),"conflict");
for(int mask=0;mask<32;mask++){
 bool B(int n)=>(mask&(1<<n))!=0;
 Test(Selector.InZone(B(0),B(1),B(2),B(3)?34u:1u,B(4))==(mask==31),"territory gate");
 var g=new Gate(B(0),B(1),B(2),B(3),B(4)?.14f:0);
 Test(new Dispatch().Ready(100,win,2,g,0)==(mask==0),"action gate");
}
var fire=new Dispatch();
Test(!fire.Ready(10,win,5,default,0) && !fire.Ready(10,win,2,default,1),"minimum and native rejection");
Test(!fire.Ready(10,win,2,new(false,false,false,false,.14f),0),"21.783");
Test(fire.Ready(1019,win,2,default,0),"22.792 only if native status ready");
Test(!fire.Ready(1019,win,2,default,99),"22.792 if game refuses");
Test(!fire.Ready(2034,win,2,new(false,false,true,false,0),0),"23.807");
fire.Sent(3000,true);
Test(!fire.Ready(5499,win,2,default,0)&&fire.Ready(5500,win,2,default,0),"dedup");
fire.Sent(5500,false);
Test(!fire.Ready(5799,win,2,default,0)&&fire.Ready(5800,win,2,default,0),"retry");
var rng=new Random(717);
for(int run=0;run<3000;run++)
{
    bool anchors=rng.Next(2)==0, exclude=rng.Next(2)==0;
    var sample=Enumerable.Range(1,rng.Next(1,73)).Select(i=>new Enemy((ulong)i,
        new(rng.Next(-24,25),rng.Next(-3,4),rng.Next(-24,25)),rng.Next(3)==0,rng.Next(6)==1,rng.Next(4)!=0)).ToArray();
    var eligible=sample.Where(x=>!exclude || !x.Protected).ToArray();
    var expected=eligible.Where(x=>x.Reachable&&(anchors||x.Marked))
        .Select(x=>new {x,near=eligible.Where(y=>Vector3.Distance(x.Pos,y.Pos)<=5).ToArray()})
        .Select(t=>new Choice(t.x.Id,t.near.Count(y=>y.Marked),t.x.Marked,t.near.Length,t.x.Pos.LengthSquared()))
        .Where(x=>x.Marks>0).OrderByDescending(x=>x.Marks).ThenByDescending(x=>x.Own).ThenByDescending(x=>x.Total)
        .ThenBy(x=>x.Distance2).ThenBy(x=>x.Id).FirstOrDefault();
    Test(Pick(sample,anchors,exclude)==expected,"reference "+run);
    rng.Shuffle(sample);
    Test(Pick(sample,anchors,exclude)==expected,"permutation "+run);
}
// Isolate the hot loop from Main's LINQ fixtures, closures and tiered recompilation.
// Warm up the same method before measuring. The timed run still permits zero bytes.
[MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
static (long Sum, long Bytes, TimeSpan Elapsed) Measure(Enemy[] sample, int count)
{
    long sum=0;
    var time=Stopwatch.GetTimestamp();
    var start=GC.GetAllocatedBytesForCurrentThread();
    for(int i=0;i<count;i++) sum+=Selector.Find(sample, Vector3.Zero, true, true).Marks;
    var bytes=GC.GetAllocatedBytesForCurrentThread()-start;
    return (sum, bytes, Stopwatch.GetElapsedTime(time));
}
var full=Enumerable.Range(1,72).Select(i=>E((ulong)i,i%10)).ToArray();
_ = Measure(full,500);
var (sum,alloc,elapsed)=Measure(full,10000);
Test(sum==720000 && alloc==0,$"selector benchmark: {sum} marks (expected 720000), {alloc} bytes (expected zero)");
Console.WriteLine($"PASS {checks} checks. 72-player selector only {elapsed.TotalMilliseconds/10:F2} us, allocation {alloc} B.");

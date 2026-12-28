using Dalamud.Bindings.ImGui;
using Dalamud.Configuration;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using NativeObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace ZanFocus;

[Serializable]
public sealed class Config : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public bool Enabled;
    public bool Anchors = true;
    public bool Exclude = true;
    public bool Logging = true;
    public bool SmiteAfter = true;
    public int Minimum = 2;
}

public sealed class Plugin : IDalamudPlugin
{
    private const string Command="/zanfocus";
    private const uint LB=29537;
    private readonly IDalamudPluginInterface pi;
    private readonly IFramework framework;
    private readonly IClientState client;
    private readonly ICondition flags;
    private readonly IObjectTable objects;
    private readonly ICommandManager commands;
    private readonly IPluginLog log;
    private readonly Config cfg;
    private readonly Dispatch fire=new();
    private readonly Enemy[] pool=new Enemy[128];
    private readonly string otherFile;
    private readonly IFontHandle? font;
    private bool open, conflict=true, fault;
    private string status="待命";
    private long next, checkAt, lastSend;
    private int lastMarks, lastTotal;
    private bool accepted;

    public Plugin(IDalamudPluginInterface pi, IFramework framework, IClientState client,
        ICondition flags, IObjectTable objects, ICommandManager commands, IPluginLog log)
    {
        this.pi=pi; this.framework=framework; this.client=client; this.flags=flags;
        this.objects=objects; this.commands=commands; this.log=log;
        cfg=pi.GetPluginConfig() as Config ?? new Config();
        cfg.Minimum=Math.Clamp(cfg.Minimum,1,8);
        otherFile=Path.Combine(pi.ConfigFile.DirectoryName!,"FFXIVPVPAuto.json");

        var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts),"msjh.ttc");
        if(File.Exists(path))
            font=pi.UiBuilder.FontAtlas.NewDelegateFontHandle(e=>e.OnPreBuild(t=>t.AddFontFromFile(path,new SafeFontConfig
                { SizePx=17,GlyphRanges=[0x20,0xff,0x2000,0x206f,0x3000,0x30ff,0x3400,0x9fff,0xff00,0xffef,0] })));
        if(!commands.AddHandler(Command,new CommandInfo(OnCommand){HelpMessage="ZanFocus - 武士斬鐵劍設定"}))
        {
            font?.Dispose();
            throw new InvalidOperationException("Command already registered: "+Command);
        }
        pi.UiBuilder.Draw+=Draw;
        pi.UiBuilder.OpenConfigUi+=Show;
        pi.UiBuilder.OpenMainUi+=Show;
        framework.Update+=Update;
    }

    public void Dispose()
    {
        framework.Update-=Update;
        if(pending!=0) EndFollow(Environment.TickCount64,"unload");
        EndDiagnostic(Environment.TickCount64,"unload");
        pi.UiBuilder.Draw-=Draw;
        pi.UiBuilder.OpenConfigUi-=Show;
        pi.UiBuilder.OpenMainUi-=Show;
        commands.RemoveHandler(Command);
        font?.Dispose();
    }

    private void OnCommand(string command,string args) => Show();
    private void Show() { open=true; checkAt=0; }

    private bool Blocked()
    {
        try
        {
            if(!pi.InstalledPlugins.Any(p=>p.InternalName=="FFXIVPVPAuto" && p.IsLoaded)) return false;
            return !Selector.OtherOff(File.ReadAllText(otherFile));
        }
        catch(Exception) { return true; }
    }

    private void Draw()
    {
        if(!open) return;
        using var scope=font?.Push();
        ImGui.SetNextWindowSize(new(510,435),ImGuiCond.FirstUseEver);
        bool visible=ImGui.Begin("ZanFocus  /  斬鐵劍###ZanFocus",ref open);
        try
        {
            if(!visible) return;
            if(conflict) ImGui.TextWrapped("暫停中。請先關閉 PvPAuto 的武士斬鐵劍模組。若仍無法確認設定，將維持暫停。");
            bool edit=ImGui.Checkbox("自動施放斬鐵劍",ref cfg.Enabled);
            if(edit)
            {
                if(pending!=0) EndFollow(Environment.TickCount64,"settings");
                fault=false; checkAt=next=0;
            }
            ImGui.SameLine();
            ImGui.TextDisabled("僅限 PvP 任務內的武士");
            ImGui.Separator();
            ImGui.SetNextItemWidth(150);
            edit |= ImGui.SliderInt("最低自身崩破人數",ref cfg.Minimum,1,8);
            edit |= ImGui.Checkbox("允許無自身崩破的敵人作為落點",ref cfg.Anchors);
            edit |= ImGui.Checkbox("排除已知保護與無敵狀態",ref cfg.Exclude);
            if(cfg.Enabled)
            {
                ImGui.Indent();
                edit |= ImGui.Checkbox("斬鐵劍後自動嘗試猛擊",ref cfg.SmiteAfter);
                ImGui.TextWrapped("只在本插件出刀後，對原範圍內可攻擊且血量比例最低的敵人嘗試一次。");
                ImGui.Unindent();
            }
            if(pending!=0 && (!cfg.SmiteAfter || !cfg.Enabled)) EndFollow(Environment.TickCount64,"settings");
            edit |= ImGui.Checkbox("記錄選人與施放判定到衛月日誌",ref cfg.Logging);
            if(edit)
            {
                EndDiagnostic(Environment.TickCount64,"settings");
                cfg.Minimum=Math.Clamp(cfg.Minimum,1,8);
                pi.SavePluginConfig(cfg);
            }
            ImGui.TextWrapped("比較當下所有可用落點，優先覆蓋最多自身崩破。達標即可出刀，不等下一波。範圍 5y，施放距離與視線由遊戲判定。");
            ImGui.Separator();
            ImGui.TextWrapped("目前狀態  "+(fault?"異常暫停，請查看日誌":!cfg.Enabled?"已關閉":conflict?"PvPAuto 衝突檢查":status));
            if(lastSend!=0)
                ImGui.TextWrapped($"上次請求  {(Environment.TickCount64-lastSend)/1000} 秒前  預估崩破 {lastMarks} / 範圍內 {lastTotal}  "+(accepted?"已送出":"未受理"));
            ImGui.TextDisabled("預估人數不代表實際命中或擊殺。");
        }
        finally { ImGui.End(); }
    }

    private void Update(IFramework _)
    {
        if(fault || (!cfg.Enabled && !open)) return;
        long now=Environment.TickCount64;
        if(now<next) return;
        next=now+200;
        try
        {
            var me=objects.LocalPlayer;
            bool active=cfg.Enabled && me!=null && Selector.InZone(client.IsLoggedIn,client.IsPvPExcludingDen,
                flags[ConditionFlag.BoundByDuty] || flags[ConditionFlag.BoundByDuty56] || flags[ConditionFlag.BoundByDuty95],
                me.ClassJob.RowId, !me.IsDead && me.CurrentHp>0);
            if((active || open) && now>=checkAt) { conflict=Blocked(); checkAt=now+1500; }
            if(!active || me==null || flags[ConditionFlag.BetweenAreas] || flags[ConditionFlag.BetweenAreas51] ||
                flags[ConditionFlag.OccupiedInCutSceneEvent] || flags[ConditionFlag.Mounted])
            {
                if(pending!=0) EndFollow(now,"inactive");
                status="等待 PvP 任務內的武士可行動"; EndDiagnostic(now,"inactive"); return;
            }
            if(conflict)
            {
                if(pending!=0) EndFollow(now,"conflict");
                EndDiagnostic(now,"conflict"); return;
            }
            if(pending!=0) { Follow(me,now); return; }
            if(fire.Waiting(now)) return;
            Scan(me,now);
        }
        catch(Exception ex)
        {
            fault=true;
            EndDiagnostic(now,"fault");
            log.Error(ex,"ZanFocus paused after error.");
        }
    }

    private unsafe void Scan(IPlayerCharacter me,long now)
    {
        var am=ActionManager.Instance();
        if(am==null || me.Address==0 || me.EntityId==0) { EndDiagnostic(now,"unavailable"); return; }
        next=now+85;
        bool guard=false;
        foreach(var s in me.StatusList)
        {
            if(s.StatusId is 3054 or 3673) guard=true;
        }
        var origin=me.Position;
        int n=0,marks=0;
        Span<nint> addresses=stackalloc nint[128];
        foreach(var ch in objects.PlayerObjects)
        {
            if(ch is not IPlayerCharacter p || p.Address==0 || p.EntityId==me.EntityId ||
                p.IsDead || p.CurrentHp==0 || !p.IsTargetable || p.GameObjectId is 0 or 0xE0000000) continue;
            var pos=p.Position;
            if(System.Numerics.Vector3.DistanceSquared(origin,pos)>32*32) continue;
            var obj=(NativeObject*)p.Address;
            if(!ActionManager.CanUseActionOnTarget(LB,obj)) continue;
            bool marked=false,protectedTarget=false;
            foreach(var s in p.StatusList)
            {
                if(s.StatusId==3202) marked |= Selector.Own(s.StatusId,s.SourceId,me.EntityId,s.RemainingTime);
                protectedTarget |= Selector.Protected(s.StatusId);
            }
            if(cfg.Exclude && protectedTarget) continue;
            if(n==pool.Length) { status="超過掃描上限"; EndDiagnostic(now,"capacity"); return; }
            if(marked) marks++;
            addresses[n]=p.Address;
            pool[n++]=new(p.GameObjectId,pos,marked,protectedTarget,false);
        }
        if(marks==0) { status="等待自身崩破"; EndDiagnostic(now,"no-marks"); return; }
        next=now+35;
        for(int i=0;i<n;i++)
        {
            var e=pool[i];
            if(!cfg.Anchors && !e.Marked) continue;
            if(ActionManager.GetActionInRangeOrLoS(LB,(NativeObject*)me.Address,(NativeObject*)addresses[i])==0)
                pool[i]=e with {Reachable=true};
        }
        var best=Selector.Find(pool.AsSpan(0,n),origin,cfg.Anchors,cfg.Exclude);
        var gate=new Gate(conflict,guard,flags[ConditionFlag.Casting],am->ActionQueued,am->AnimationLock);
        uint result=best.Id==0?uint.MaxValue:am->GetActionStatus(ActionType.Action,LB,best.Id);
        // A temporarily invalid main target must not hide another legal center.
        if(result!=0 && gate.Reason==null && best.Marks>=cfg.Minimum)
        {
            for(int i=0;i<n;i++)
                if(pool[i].Reachable && am->GetActionStatus(ActionType.Action,LB,pool[i].Id)!=0)
                    pool[i]=pool[i] with { Reachable=false };
            var fallback=Selector.Find(pool.AsSpan(0,n),origin,cfg.Anchors,cfg.Exclude);
            if(fallback.Marks>=cfg.Minimum) { best=fallback; result=0; }
            else next=now+95;
        }
        status=best.Id==0?"沒有可達落點":best.Marks<cfg.Minimum?"未達最低人數":
            gate.Reason ?? (result==0?"已就緒":"等待技能可用");
        bool ready=fire.Ready(now,best,cfg.Minimum,gate,result);
        // Take the pre-action snapshot here, but defer formatting and logging until after UseAction.
        Observation sample=default;
        if(cfg.Logging)
        {
            try
            {
                sample=new(now,marks,best,cfg.Minimum,gate,result,ready,
                    me.IsCasting,am->CastActionId,am->CastTimeElapsed,am->CastTimeTotal,
                    am->LastUsedActionSequence,am->LastHandledActionSequence);
            }
            catch(Exception) { EndDiagnostic(now,"snapshot-unavailable"); }
        }
        if(!ready) { Report(sample); return; }
        if(Blocked()) { conflict=true; checkAt=now+1500; Report(sample,"conflict"); return; }
        if(objects.SearchById(best.Id) is not IPlayerCharacter target || target.IsDead || !target.IsTargetable ||
           target.Address==0 || target.GameObjectId!=best.Id) { Report(sample,"target-lost"); return; }
        if(am->GetActionStatus(ActionType.Action,LB,best.Id)!=0) { Report(sample,"status-changed"); return; }
        var before=am->LastUsedActionSequence;
        var previous=am->LastHandledActionSequence;
        accepted=am->UseAction(ActionType.Action,LB,best.Id);
        pending=0;
        if(accepted && cfg.SmiteAfter && am->LastUsedActionSequence!=before &&
           am->LastUsedActionSequence!=previous)
        {
            sequence=am->LastUsedActionSequence;
            lastWait=null;
            owner=me.EntityId;
            territory=client.TerritoryType;
            for(int i=0;i<n;i++)
                if(System.Numerics.Vector3.DistanceSquared(pool[i].Pos,target.Position)<=25f)
                    survivors[pending++]=pool[i].Id;
            next=now+30;
        }
        fire.Sent(now,accepted);
        lastSend=now; lastMarks=best.Marks; lastTotal=best.Total;
        status=accepted?"已送出施放請求":"遊戲未受理";
        if(cfg.Logging) Report(sample,accepted?"accepted":"rejected",am->LastUsedActionSequence);
    }

    private readonly Diagnostics trace=new();

    private void EndDiagnostic(long now,string cause)
    {
        if(!cfg.Logging) { trace.Reset(); return; }
        if(!trace.Tracking) return;
        try
        {
            if(trace.End(now,cause) is { } line) log.Information(line);
        }
        catch(Exception) { trace.Reset(); } // A diagnostic failure must not pause the plugin.
    }

    private void Report(in Observation sample,string outcome="none",ushort? after=null)
    {
        if(!cfg.Logging || sample.Minimum==0) return;
        try
        {
            if(trace.Observe(sample,outcome,after) is { } line) log.Information(line);
            if(after.HasValue)
                log.Information($"[Zan] submitted={accepted} expectedMarks={sample.Best.Marks} expectedTotal={sample.Best.Total} before={sample.Used} after={after} tick={sample.Now} smiteEnabled={cfg.SmiteAfter} smiteCandidates={pending}");
        }
        catch(Exception) { trace.Reset(); }
    }

    private const uint Smite=43248;
    private readonly ulong[] survivors=new ulong[128];
    private int pending;
    private ushort sequence;
    private uint owner,territory;

    // Keep only the last wait sample. No log per poll or extra action/status probes.
    private string? lastWait;
    private long lastWaitAt;
    private void WaitForSmite(long now,string reason)
    {
        if(!cfg.Logging) return;
        lastWait=reason;
        lastWaitAt=now;
    }

    private void EndFollow(long now,string reason,ushort? used=null,uint? actionId=null,
        uint? statusCode=null,bool? submitted=null,double? hp=null,ushort? after=null)
    {
        pending=0;
        if(!cfg.Logging) return;
        try
        {
            // Report only the first failed check. A queue or sequence change alone
            // cannot identify the caller, or prove that another action landed.
            var text=new System.Text.StringBuilder(192);
            var ci=System.Globalization.CultureInfo.InvariantCulture;
            text.Append(ci,$"[Zan] Smite seq={sequence}");
            if(submitted.HasValue) text.Append(ci,$" submitted={submitted} hp={hp:P1} after={after}");
            text.Append(ci,$" reason={reason} tick={now} elapsedMs={now-lastSend}");
            if(used.HasValue) text.Append(ci,$" used={used}");
            if(actionId.HasValue) text.Append(ci,$" actionId={actionId}");
            if(statusCode.HasValue) text.Append(ci,$" status={statusCode}");
            if(lastWait!=null) text.Append(ci,$" lastWait={lastWait} lastWaitMs={lastWaitAt-lastSend}");
            log.Information(text.ToString());
        }
        catch(Exception) { } // Failure to log a completed decision must not pause the plugin.
    }

    private unsafe void Follow(IPlayerCharacter me,long now)
    {
        if(pending==0) return;
        if(!cfg.SmiteAfter || !cfg.Enabled) { EndFollow(now,"disabled"); return; }
        if(conflict) { EndFollow(now,"conflict"); return; }
        if(me.IsDead) { EndFollow(now,"dead"); return; }
        if(me.EntityId!=owner) { EndFollow(now,"owner-changed"); return; }
        if(territory!=client.TerritoryType) { EndFollow(now,"territory-changed"); return; }
        if(now-lastSend>2200) { EndFollow(now,"expired"); return; }
        var am=ActionManager.Instance();
        if(am==null) { EndFollow(now,"manager-unavailable"); return; }
        if(me.Address==0) { EndFollow(now,"player-unavailable"); return; }
        var used=am->LastUsedActionSequence;
        if(used!=sequence) { EndFollow(now,"sequence-changed",used); return; }
        if(am->ActionQueued) { EndFollow(now,"queued",used,cfg.Logging?am->QueuedActionId:null); return; }
        if(flags[ConditionFlag.Casting]) { EndFollow(now,"casting",used,cfg.Logging?am->CastActionId:null); return; }
        if(am->IsRecastTimerActive(ActionType.Action,Smite)) { EndFollow(now,"cooldown",used); return; }
        foreach(var s in me.StatusList)
            if(s.StatusId is 3054 or 3673) { EndFollow(now,"guard",used); return; }
        next=now+35;
        if(am->LastHandledActionSequence!=sequence) { WaitForSmite(now,"response"); return; }
        if(am->AnimationLock>0 || !float.IsFinite(am->AnimationLock)) { WaitForSmite(now,"animation-lock"); return; }
        if(!am->IsRecastTimerActive(ActionType.Action,LB)) { WaitForSmite(now,"lb-recast"); return; }
        ulong pick=0;
        double lowest=double.PositiveInfinity;
        for(int i=0;i<pending;i++)
        {
            if(objects.SearchById(survivors[i]) is not IPlayerCharacter p || p.Address==0 ||
               p.GameObjectId!=survivors[i] || p.IsDead || p.CurrentHp==0 || p.MaxHp==0 || !p.IsTargetable) continue;
            double ratio=(double)p.CurrentHp/p.MaxHp;
            if(ratio>lowest || (ratio==lowest && p.GameObjectId>=pick)) continue;
            bool protectedNow=false;
            if(cfg.Exclude)
                foreach(var s in p.StatusList) protectedNow |= Selector.Protected(s.StatusId);
            if(protectedNow || !ActionManager.CanUseActionOnTarget(Smite,(NativeObject*)p.Address) ||
               ActionManager.GetActionInRangeOrLoS(Smite,(NativeObject*)me.Address,(NativeObject*)p.Address)!=0 ||
               am->GetActionStatus(ActionType.Action,Smite,p.GameObjectId)!=0) continue;
            pick=p.GameObjectId;
            lowest=ratio;
        }
        if(pick==0) { WaitForSmite(now,"no-target"); return; }
        pending=0;
        if(Blocked()) { conflict=true; checkAt=now+1500; EndFollow(now,"final-conflict",used); return; }
        used=am->LastUsedActionSequence;
        if(used!=sequence) { EndFollow(now,"final-sequence-changed",used); return; }
        if(am->ActionQueued) { EndFollow(now,"final-queued",used,cfg.Logging?am->QueuedActionId:null); return; }
        var result=am->GetActionStatus(ActionType.Action,Smite,pick);
        if(result!=0) { EndFollow(now,"final-status",used,statusCode:result); return; }
        bool sent=am->UseAction(ActionType.Action,Smite,pick);
        status=sent?"已送出猛擊請求":"猛擊未受理";
        if(cfg.Logging) EndFollow(now,sent?"accepted":"rejected",used,submitted:sent,hp:lowest,after:am->LastUsedActionSequence);
    }
}

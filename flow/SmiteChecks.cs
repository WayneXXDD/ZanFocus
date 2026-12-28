partial class Run
{
    static unsafe void CheckSmite()
    {
        const long sentAt=10000;
        int checks=0;
        var self=new IPlayerCharacter(999,0);
        var pair=new IPlayerCharacter[]{new(1,1,new Effect(3202)),new(2,2,new Effect(3202))};
        void Require(bool ok,string test)
        {
            if(!ok) throw new Exception("Smite check: "+test);
            checks++;
        }

        Run Start(ushort seq=1,bool logging=true)
        {
            *ActionManager.ptr=default;
            ActionManager.ptr->LastUsedActionSequence=unchecked((ushort)(seq-1));
            ActionManager.ptr->LastHandledActionSequence=ActionManager.ptr->LastUsedActionSequence;
            self.MissingAddress=false;
            self.StatusList=[];
            var r=new Run();
            r.cfg.Logging=logging;
            r.objects.PlayerObjects=pair;
            r.Scan(self,sentAt);
            Require(r.sequence==seq && r.pending==2 && r.next==sentAt+30,"armed");
            Require(!logging || r.log.Lines.Last().Contains("smiteEnabled=True smiteCandidates=2"),"candidate count");
            ActionManager.ptr->LastHandledActionSequence=seq;
            r.log.Lines.Clear();
            return r;
        }

        void Finish(Run r,string reason,int ms=117,int attempts=0,string field="")
        {
            r.Follow(self,sentAt+ms);
            r.Follow(self,sentAt+ms+35);
            Require(r.pending==0 && ActionManager.ptr->smiteAttempts==attempts,"single decision "+reason);
            var line=r.log.Lines.Single();
            Require(line.StartsWith($"[Zan] Smite seq={r.sequence} ") &&
                line.Contains($" reason={reason} tick={sentAt+ms} elapsedMs={ms}") &&
                line.Contains(field),line);
        }

        // Same intervals as two observed terminations. Exercise hypothetical causes independently.
        var a=Start(2352);
        ActionManager.ptr->LastHandledActionSequence=2351;
        a.Follow(self,sentAt+30);
        Require(a.next==sentAt+65 && a.log.Lines.Count==0 && ActionManager.ptr->lbRecasts==0,"unhandled response");
        ActionManager.ptr->LastHandledActionSequence=2352;
        ActionManager.ptr->AnimationLock=.01f;
        a.Follow(self,sentAt+250);
        ActionManager.ptr->LastUsedActionSequence=2353;
        ActionManager.ptr->ActionQueued=true;
        a.flags.Clear(); // A short-circuited casting check must never run.
        Finish(a,"sequence-changed",517,field:"used=2353 lastWait=animation-lock lastWaitMs=250");
        Require(ActionManager.ptr->smiteRecasts==2 && ActionManager.ptr->lbRecasts==0,"sequence first");

        var b=Start(2459);
        b.flags.Clear();
        ActionManager.ptr->ActionQueued=true;
        ActionManager.ptr->QueuedActionId=41577;
        Finish(b,"queued",field:"used=2459 actionId=41577");
        Require(ActionManager.ptr->smiteRecasts==0,"queue first");

        var cast=Start();
        cast.flags[ConditionFlag.Casting]=true;
        ActionManager.ptr->CastActionId=29530;
        ActionManager.ptr->cooldown=true;
        Finish(cast,"casting",field:"actionId=29530");
        Require(ActionManager.ptr->smiteRecasts==0,"casting first");
        var cd=Start();
        ActionManager.ptr->cooldown=true;
        Finish(cd,"cooldown");
        Require(ActionManager.ptr->smiteRecasts==1 && ActionManager.ptr->lbRecasts==0,"cooldown probes");
        var guard=Start();
        self.StatusList=[new(3673)];
        Finish(guard,"guard");
        var lost=Start();
        self.MissingAddress=true;
        Finish(lost,"player-unavailable");
        var missing=Start();
        var previous=ActionManager.ptr;
        ActionManager.ptr=null;
        try { missing.Follow(self,sentAt+35); }
        finally { ActionManager.ptr=previous; }
        Require(missing.pending==0 && missing.log.Lines.Single().Contains("reason=manager-unavailable"),"manager unavailable");
        var owner=Start();
        owner.owner++;
        Finish(owner,"owner-changed");
        var territory=Start();
        territory.client.TerritoryType++;
        Finish(territory,"territory-changed");

        foreach(string wait in new[]{"response","animation-lock","lb-recast","no-target"})
        {
            var r=Start();
            if(wait=="response") ActionManager.ptr->LastHandledActionSequence=0;
            if(wait=="animation-lock") ActionManager.ptr->AnimationLock=float.NaN;
            if(wait=="lb-recast") ActionManager.ptr->lbMissing=true;
            if(wait=="no-target") r.objects.Lost=true;
            for(int ms=30;ms<=2200;ms+=35) r.Follow(self,sentAt+ms);
            Require(r.log.Lines.Count==0 && r.next==sentAt+2235 && r.pending==2,"bounded waits "+wait);
            Finish(r,"expired",2201,field:$"lastWait={wait} lastWaitMs=2200");
        }

        var conflict=Start();
        conflict.other=true;
        Finish(conflict,"final-conflict");
        var seqChange=Start();
        seqChange.beforeFinalCheck=()=>ActionManager.ptr->LastUsedActionSequence++;
        Finish(seqChange,"final-sequence-changed",field:"used=2");
        var queue=Start();
        queue.beforeFinalCheck=()=>ActionManager.ptr->ActionQueued=true;
        Finish(queue,"final-queued");
        Require(ActionManager.ptr->smiteStatuses==1,"final status skipped");
        var status=Start();
        status.beforeFinalCheck=()=>ActionManager.ptr->blocked=999;
        Finish(status,"final-status",field:"status=1");
        Require(ActionManager.ptr->smiteStatuses==2,"single status recheck");
        var rejected=Start();
        ActionManager.ptr->reject=true;
        Finish(rejected,"rejected",attempts:1,field:"submitted=False");
        var ok=Start(0);
        Finish(ok,"accepted",2200,1,"after=1");
        Require(ActionManager.ptr->smote==1,"sequence wrap and deadline");

        foreach(bool logging in new[]{true,false})
        foreach(bool queued in new[]{true,false})
        {
            var r=Start(logging:logging);
            r.log.Fail=true;
            ActionManager.ptr->ActionQueued=queued;
            r.Follow(self,sentAt+30);
            r.Follow(self,sentAt+65);
            Require(r.log.Lines.Count==0 && r.pending==0 &&
                ActionManager.ptr->smiteAttempts==(queued?0:1),"logging must not affect actions");
        }
        Console.WriteLine($"PASS {checks} Smite diagnostic and branch checks");
    }
}

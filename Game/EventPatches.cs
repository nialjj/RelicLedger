using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using RelicLedger.Core;

namespace RelicLedger.Game;

/// <summary>Observes numeric hooks once, in their actual game order. Never replays a hook.</summary>
public static class EventPatches
{
    private static readonly AsyncLocal<DamageRun?> Damage = new();
    private static readonly AsyncLocal<bool> AllowDamage = new();
    private static readonly AsyncLocal<Calculation?> MathFrame = new();
    private static readonly AsyncLocal<BlockRun?> Block = new();
    private static readonly AsyncLocal<DrawPlan?> Draw = new();
    private static readonly AsyncLocal<ReductionFrame?> Reductions = new();
    private static readonly ConditionalWeakTable<DamageResult, ReductionFrame> ResolvedReductions = new();
    private static readonly Dictionary<Player, DrawPlan> DrawPlans = new();
    private static readonly PowerProvenance Powers = new();
    private static readonly ConditionalWeakTable<PowerModel, PowerKey> PowerKeys = new();
    private static long _powerId;
    private sealed class PowerKey { public string Key = Interlocked.Increment(ref _powerId).ToString(); }
    private sealed class DamageRun { public readonly Dictionary<Creature, Queue<Calculation>> Pending = new(); }
    private sealed class Calculation
    {
        public DamageAttribution Attribution;
        public Creature Target;
        public decimal Final;
        public readonly Dictionary<RelicSource,decimal> IncomingReductions = new();
        public (RelicSource source, decimal delta)? NestedMultiplier;
        public Calculation(Creature target, decimal amount) { Target=target; Attribution=DamageAttribution.Create(amount); }
    }
    private sealed class BlockRun { public Creature Target; public Calculation? Calculation; public BlockRun(Creature c) { Target=c; } }
    private sealed class DrawPlan
    {
        public decimal Base;
        public readonly Dictionary<RelicSource, decimal> Extras = new();
        public DrawPlan(decimal count) { Base=count; }
    }
    private sealed class ReductionFrame
    {
        public readonly Dictionary<RelicSource,decimal> Values=new();
        public readonly List<(Creature target, RelicSource source, decimal amount)> LateBonuses=new();
    }

    public static void ResetCombat()
    {
        lock (Tracker.Gate) { Powers.Clear(); DrawPlans.Clear(); }
        Damage.Value=null; MathFrame.Value=null; Block.Value=null; Draw.Value=null;
        AllowDamage.Value=false; Reductions.Value=null;
    }

    public static void Install(Harmony harmony)
    {
        ObservedEffects.Install(harmony);
        var damage = typeof(CreatureCmd).GetMethods().Single(m => m.Name=="Damage" && m.GetParameters().Length==8 && m.GetParameters()[1].ParameterType==typeof(IEnumerable<DamageTargetData>));
        Patch(harmony, damage, nameof(DamagePrefix), finalizer:nameof(DamageFinalizer));
        Patch(harmony, AccessTools.Method(typeof(Hook), "ModifyDamage"), nameof(AllowPrefix), finalizer:nameof(AllowFinalizer));
        Patch(harmony, AccessTools.Method(typeof(Hook), "ModifyDamageInternal"), nameof(MathPrefix), nameof(MathPostfix), nameof(MathFinalizer), nameof(ObserveModifiers));
        Patch(harmony, AccessTools.Method(typeof(CreatureCmd), "ApplyDamageResults"), nameof(ApplyPrefix));
        Patch(harmony, AccessTools.Method(typeof(CreatureCmd), "GetDamageResults"), nameof(ResultsPrefix), nameof(ResultsPostfix), nameof(ResultsFinalizer));
        var gainBlock=typeof(CreatureCmd).GetMethods().Single(m=>m.Name=="GainBlock" && m.GetParameters()[1].ParameterType==typeof(decimal));
        Patch(harmony,gainBlock,nameof(BlockPrefix),finalizer:nameof(BlockFinalizer));
        Patch(harmony,AccessTools.Method(typeof(Hook),"ModifyBlock"),nameof(BlockMathPrefix),nameof(BlockMathPostfix),nameof(MathFinalizer),nameof(ObserveModifiers));
        Patch(harmony,AccessTools.Method(typeof(Hook),"ModifyHandDraw"),nameof(DrawMathPrefix),nameof(DrawMathPostfix),nameof(DrawMathFinalizer),nameof(ObserveModifiers));
        Patch(harmony,AccessTools.Method(typeof(Hook),"ModifyHpLost"),transpiler:nameof(ObserveModifiers));
        Patch(harmony,AccessTools.Method(typeof(PaperPhrog),"ModifyVulnerableMultiplier"),postfix:nameof(NestedMultiplierPostfix));
        Patch(harmony,AccessTools.Method(typeof(PaperKrane),"ModifyWeakMultiplier"),postfix:nameof(NestedMultiplierPostfix));
        Patch(harmony,AccessTools.Method(typeof(CardPileCmd),"DrawInternal"),nameof(DrawPrefix),nameof(DrawPostfix));
    }

    private static void Patch(Harmony h, MethodInfo? original, string? prefix=null,string? postfix=null,string? finalizer=null,string? transpiler=null)
    {
        if(original==null) throw new MissingMethodException("Required v0.115.0 hook is missing.");
        HarmonyMethod? M(string? name)=>name==null?null:new HarmonyMethod(typeof(EventPatches),name);
        h.Patch(original,M(prefix),M(postfix),M(transpiler),M(finalizer));
    }

    // AsyncLocal captures the command's execution context across every await.
    private static void DamagePrefix(out DamageRun? __state) { __state=Damage.Value; Damage.Value=new(); }
    private static Exception? DamageFinalizer(Exception? __exception,DamageRun? __state) { Damage.Value=__state; return __exception; }
    private static void AllowPrefix(CardPreviewMode previewMode,out bool __state) { __state=AllowDamage.Value; AllowDamage.Value=Damage.Value!=null && previewMode==CardPreviewMode.None; }
    private static Exception? AllowFinalizer(Exception? __exception,bool __state) { AllowDamage.Value=__state; return __exception; }
    private static void MathPrefix(Creature target,decimal damage,out Calculation? __state)
    { __state=MathFrame.Value; MathFrame.Value=AllowDamage.Value && target!=null?new(target,damage):null; }
    private static void MathPostfix(decimal __result)
    {
        if(MathFrame.Value is not {} calc || Damage.Value is not {} run) return;
        calc.Final=Math.Max(0,__result);
        if(!run.Pending.TryGetValue(calc.Target,out var queue))run.Pending[calc.Target]=queue=new();
        queue.Enqueue(calc);
    }
    private static Exception? MathFinalizer(Exception? __exception,Calculation? __state) { MathFrame.Value=__state; return __exception; }
    private static void ApplyPrefix(DamageResults results)
    {
        try
        {
            var result=results.original;
            // Two redirected parts of a hit can land on one creature.
            var remaining=new[]{result,results.preBlockRedirect,results.unblockedRedirect,results.blockRedirect}
                .Where(r=>r!=null && r.Receiver.IsEnemy).Distinct()
                .GroupBy(r=>r!.Receiver).ToDictionary(g=>g.Key,g=>(decimal)Math.Min(g.Sum(r=>r!.UnblockedDamage),g.Key.CurrentHp));
            if(ResolvedReductions.TryGetValue(result,out var reduced))
            {
                ResolvedReductions.Remove(result);
                foreach(var pair in reduced.Values)Tracker.Record(pair.Key,Metric.DamageReduced,pair.Value);
                foreach(var bonus in reduced.LateBonuses)
                {
                    var available=remaining.GetValueOrDefault(bonus.target);
                    var credited=Math.Min(available,bonus.amount);
                    Tracker.Record(bonus.source,Metric.BonusDamage,credited);
                    remaining[bonus.target]=available-credited;
                }
            }
            var target=result.OriginalTarget ?? result.Receiver;
            if(Damage.Value is not {} run || !run.Pending.TryGetValue(target,out var queue) || queue.Count==0)return;
            var calc=queue.Dequeue();
            foreach(var pair in calc.IncomingReductions)Tracker.Record(pair.Key,Metric.DamageReduced,pair.Value);
            // A post-block increase (e.g. The Boot) must not inflate earlier shares.
            var actual=remaining.Values.Sum();
            foreach(var pair in calc.Attribution.Finish(Math.Min(calc.Final,actual)))
                Tracker.Record(pair.Key,Metric.BonusDamage,pair.Value);
        }
        catch(Exception ex){Tracker.Log("Damage attribution: "+ex.Message);}
    }
    private static void ResultsPrefix(DamagePreviewTiming timing,out ReductionFrame? __state)
    {__state=Reductions.Value;Reductions.Value=Damage.Value!=null && timing==DamagePreviewTiming.None?new():null;}
    private static void ResultsPostfix(DamageResults __result)
    {
        if(Reductions.Value is {} frame && __result.original!=null)
        {ResolvedReductions.Remove(__result.original);ResolvedReductions.Add(__result.original,frame);}
    }
    private static Exception? ResultsFinalizer(Exception? __exception,ReductionFrame? __state)
    {Reductions.Value=__state;return __exception;}

    private static void BlockPrefix(Creature creature,out BlockRun? __state) { __state=Block.Value; Block.Value=new(creature); }
    private static Exception? BlockFinalizer(Exception? __exception,BlockRun? __state) { Block.Value=__state; return __exception; }
    private static void BlockMathPrefix(Creature target,decimal block,out Calculation? __state)
    { __state=MathFrame.Value; MathFrame.Value=Block.Value!=null?new(target,block):null; }
    private static void BlockMathPostfix(decimal __result)
    {
        if(MathFrame.Value is not {} calc || Block.Value is not {} run)return;
        calc.Final=Math.Max(0,__result);run.Calculation=calc;
    }
    public static void RecordBlockGain(Creature creature,decimal amount,RelicSource? directSource)
    {
        if(Tracker.Current is not {} ledger || amount<=0)return;
        var key=ObservedEffects.CreatureKey(creature);
        void QueueBase(decimal granted)
        {
            if(directSource == null && EffectScopes.CurrentPlating is {} plating && ReferenceEquals(plating.Owner,creature))
            {
                var powerKey=PowerKeys.GetValue(plating,_=>new()).Key;
                var portions=Powers.Attribute(powerKey,granted);
                if(portions.Count>0)
                {
                    ledger.GainSharedBlock(key,granted,portions);
                    return;
                }
            }
            ledger.GainBlock(key,granted,directSource);
        }
        if(Block.Value is { Calculation: {} calc } run && ReferenceEquals(run.Target,creature))
        {
            run.Calculation=null;
            var shares=calc.Attribution.Finish(Math.Min(calc.Final,amount));
            var bonus=shares.Values.Sum();
            // Queue the base grant before extra Dexterity block. Small hits
            // fully absorbed by the base must not spend the modifier first.
            if(amount>bonus)QueueBase(amount-bonus);
            foreach(var p in shares)ledger.GainBlock(key,p.Value,p.Key);
            return;
        }
        QueueBase(amount);
    }

    public static void ObservePower(PowerModel power,int oldAmount,int newAmount,RelicSource? source)
    {
        lock(Tracker.Gate)
        {
            var key=PowerKeys.GetValue(power,_=>new()).Key;
            if(Powers.Amount(key)==0 && oldAmount>0)Powers.Set(key,oldAmount);
            if (power is AimPower && newAmount < oldAmount)
                FoolEffects.ObservePowerChange(power,oldAmount,newAmount);
            Powers.Set(key,Math.Max(0,newAmount),source);
            if (source == null || newAmount == oldAmount) return;
            if (newAmount < oldAmount)
            {
                if (power is FocusPower) Tracker.Record(source, Metric.FocusLost, (decimal)oldAmount - newAmount);
                return;
            }
            Tracker.Record(source, Metric.PowersApplied, newAmount - Math.Max(0,oldAmount));
            // Count the actual delta even when Focus or Strength starts below zero.
            Metric? effect = power switch
            {
                AimPower => Metric.Aim,
                FocusPower => Metric.Focus,
                StretchPower => Metric.Stretch,
                StrengthPower => Metric.Strength,
                DexterityPower => Metric.Dexterity,
                ThornsPower => Metric.Thorns,
                PlatingPower => Metric.Plating,
                VigorPower => Metric.Vigor,
                PoisonPower => Metric.Poison,
                DoomPower => Metric.Doom,
                VulnerablePower => Metric.Vulnerable,
                WeakPower => Metric.Weak,
                ArtifactPower => Metric.Artifact,
                IntangiblePower => Metric.Intangible,
                _ => null
            };
            if (effect is { } metric) Tracker.Record(source, metric, (decimal)newAmount - oldAmount);
        }
    }
    internal static IReadOnlyDictionary<RelicSource, decimal> PowerShares(PowerModel power)
    {
        lock (Tracker.Gate) return Powers.Shares(PowerKeys.GetValue(power, _ => new()).Key);
    }

    public static RelicSource? PowerSource(PowerModel power)
    {
        lock(Tracker.Gate)
        {
            var key=PowerKeys.GetValue(power,_=>new()).Key;
            var shares=Powers.Shares(key);
            if(shares.Count!=1)return null;
            var pair=shares.First();return pair.Value>=Powers.Amount(key)?pair.Key:null;
        }
    }
    private static void AttributeAdd(AbstractModel model,decimal amount)
    {
        if(amount==0 || MathFrame.Value is not {} calc)return;
        if(model is RelicModel relic){calc.Attribution.Add(amount,Tracker.Source(relic));return;}
        if(model is PowerModel power && amount>0)
        {
            lock(Tracker.Gate)
            {
                var key=PowerKeys.GetValue(power,_=>new()).Key;
                if(Powers.Amount(key)==0 && power.Amount>0)Powers.Set(key,power.Amount);
                var shares=Powers.Attribute(key,amount);
                foreach(var p in shares)calc.Attribution.Add(p.Value,p.Key);
                calc.Attribution.Add(amount-shares.Values.Sum());
            }
            return;
        }
        calc.Attribution.Add(amount);
    }
    private static RelicSource? ModelSource(AbstractModel model)=>model is RelicModel r?Tracker.Source(r):model is PowerModel p?PowerSource(p):null;
    private static void SyncMath(decimal actual)
    {
        // Enchantments and other unobserved stages remain unattributed. Rebase before
        // each real callback instead of incorrectly assigning their value to a relic.
        if(MathFrame.Value is {} calc && calc.Attribution.Value!=actual)
            calc.Attribution.Add(actual-calc.Attribution.Value);
    }

    // Replacing a virtual call with this equivalent static call observes its one real invocation.
    private static IEnumerable<CodeInstruction> ObserveModifiers(IEnumerable<CodeInstruction> instructions)
    {
        foreach(var instruction in instructions)
        {
            if(instruction.opcode==OpCodes.Callvirt && instruction.operand is MethodInfo method && method.DeclaringType==typeof(AbstractModel))
            {
                var wrapper=AccessTools.Method(typeof(EventPatches),"Observe"+method.Name);
                if(wrapper!=null){instruction.opcode=OpCodes.Call;instruction.operand=wrapper;}
            }
            yield return instruction;
        }
    }
    private static decimal ObserveModifyDamageAdditive(AbstractModel m,Creature t,decimal a,ValueProp p,Creature d,CardModel c,CardPlay play)
    {var value=m.ModifyDamageAdditive(t,a,p,d,c,play);SyncMath(a);AttributeAdd(m,value);return value;}
    private static decimal ObserveModifyDamageMultiplicative(AbstractModel m,Creature t,decimal a,ValueProp p,Creature d,CardModel c,CardPlay play)
    {
        if(MathFrame.Value is {} calc)calc.NestedMultiplier=null;
        var value=m.ModifyDamageMultiplicative(t,a,p,d,c,play);
        ObserveMultiplier(m,a,value);
        return value;
    }
    private static decimal ObserveModifyDamageMultiplicativeLate(AbstractModel m,Creature t,decimal a,ValueProp p,Creature d,CardModel c,CardPlay play)
    {var value=m.ModifyDamageMultiplicativeLate(t,a,p,d,c,play);ObserveMultiplier(m,a,value);return value;}
    // Weak and Vulnerable call these relics directly inside the power callback.
    // Keep only the change in the multiplier, never the power's entire effect.
    private static void NestedMultiplierPostfix(RelicModel __instance,decimal __1,decimal __result)
    {
        if(__1!=__result && MathFrame.Value is {} calc && AllowDamage.Value && Tracker.Source(__instance) is {} source)
            calc.NestedMultiplier=(source,__result-__1);
    }
    private static void ObserveMultiplier(AbstractModel model,decimal before,decimal factor)
    {
        if(MathFrame.Value is not {} calc)return;
        SyncMath(before);
        var nested=calc.NestedMultiplier;
        calc.NestedMultiplier=null;
        var baseFactor=factor-(nested?.delta??0);
        if(baseFactor!=1)
        {
            var source=ModelSource(model);
            calc.Attribution.Multiply(baseFactor,source);
            ObserveIncoming(calc,source,before,before*baseFactor);
        }
        if(nested is {} change)
        {
            calc.Attribution.Add(before*change.delta,change.source);
            ObserveIncoming(calc,change.source,before*baseFactor,before*factor);
        }
    }
    private static void ObserveIncoming(Calculation calc,RelicSource? source,decimal before,decimal after)
    {
        if(source==null || calc.Target.IsEnemy || after>=before)return;
        // This measures a modifier stage, independently of block consumption.
        var reduction=decimal.Truncate(Math.Max(0,before))-decimal.Truncate(Math.Max(0,after));
        if(reduction>0)calc.IncomingReductions[source]=calc.IncomingReductions.GetValueOrDefault(source)+reduction;
    }
    private static decimal ObserveModifyBlockAdditive(AbstractModel m,Creature t,decimal a,ValueProp p,CardModel c,CardPlay play)
    {var value=m.ModifyBlockAdditive(t,a,p,c,play);SyncMath(a);AttributeAdd(m,value);return value;}
    private static decimal ObserveModifyBlockMultiplicative(AbstractModel m,Creature t,decimal a,ValueProp p,CardModel c,CardPlay play)
    {var value=m.ModifyBlockMultiplicative(t,a,p,c,play);SyncMath(a);if(value!=1)MathFrame.Value?.Attribution.Multiply(value,value>1?ModelSource(m):null);return value;}

    private static void DrawMathPrefix(Player player,decimal originalCardCount,out DrawPlan? __state)
    {__state=Draw.Value;Draw.Value=new(originalCardCount);}
    private static void DrawMathPostfix(Player player) { if(Draw.Value is {} plan)lock(Tracker.Gate)DrawPlans[player]=plan; }
    private static Exception? DrawMathFinalizer(Exception? __exception,DrawPlan? __state) {Draw.Value=__state;return __exception;}
    private static decimal ObserveModifyHandDraw(AbstractModel m,Player p,decimal a)
    {var value=m.ModifyHandDraw(p,a);AddDraw(m,value-a);return value;}
    private static decimal ObserveModifyHandDrawLate(AbstractModel m,Player p,decimal a)
    {var value=m.ModifyHandDrawLate(p,a);AddDraw(m,value-a);return value;}
    private static void AddDraw(AbstractModel m,decimal extra)
    {
        if(extra==0 || Draw.Value is not {} plan)return;
        if(extra>0 && ModelSource(m) is {} source)
            plan.Extras[source]=plan.Extras.GetValueOrDefault(source)+extra;
        else
            // Unowned bonuses also fill hand slots. Only the remaining draws
            // above this baseline can have come from observed relics.
            plan.Base+=extra;
    }
    private sealed record DrawState(RelicSource? Source,DrawPlan? Plan,Ledger? Ledger,string? Fight);
    private static void DrawPrefix(Player player,bool fromHandDraw,out DrawState __state)
    {
        DrawPlan? plan=null;
        lock(Tracker.Gate)
        {
            if(fromHandDraw)DrawPlans.Remove(player,out plan);
            if(plan is { Extras.Count: > 0 } && player.PlayerCombatState is { TurnNumber: 1 } pcs)
            {
                // SetupPlayerTurn raises the requested count for eligible Innates
                // after ModifyHandDraw has returned.
                try
                {
                    var innate=pcs.DrawPile.Cards.Count(c=>c.Keywords.Contains(CardKeyword.Innate)
                        && c.Enchantment?.ShouldStartAtBottomOfDrawPile!=true);
                    plan.Base=Math.Max(plan.Base,innate);
                }
                catch(Exception ex){plan=null;Tracker.Log("Opening hand attribution: "+ex.Message);}
            }
            __state=new(EffectScopes.Current,plan,Tracker.Current,Tracker.Current?.ActiveFightId);
        }
    }
    private static void DrawPostfix(ref Task<IEnumerable<CardModel>> __result,DrawState __state)
    {__result=CountDraw(__result,__state);}
    private static async Task<IEnumerable<CardModel>> CountDraw(Task<IEnumerable<CardModel>> original,DrawState state)
    {
        var cards=await original;
        try
        {
            lock(Tracker.Gate)
            {
                if(state.Ledger==null || !ReferenceEquals(state.Ledger,Tracker.Current)
                    || state.Ledger.ActiveFightId!=state.Fight)return cards;
                var count=cards.Count();
                if(state.Source!=null)Tracker.Record(state.Source,Metric.CardsDrawn,count);
                else if(state.Plan is {} plan)
                {
                    var extra=Math.Max(0,count-decimal.Ceiling(Math.Max(0,plan.Base)));
                    var requested=plan.Extras.Values.Sum();
                    var available=Math.Min(extra,requested);
                    var remaining=available;
                    foreach(var pair in plan.Extras)
                    {
                        var amount=Math.Min(remaining,available*pair.Value/requested);
                        Tracker.Record(pair.Key,Metric.CardsDrawn,amount);
                        remaining-=amount;
                    }
                }
            }
        }
        catch(Exception ex){Tracker.Log("Draw attribution: "+ex.Message);}
        return cards;
    }

    private static decimal ObserveHp(AbstractModel m,Creature target,decimal before,decimal after)
    {
        // The game calculates HP-loss results twice. Only the result object eventually
        // applied to the creature is committed, so previews and stale calculations add nothing.
        if(Reductions.Value is not {} frame || before==after || ModelSource(m) is not {} source)return after;
        var oldHpLoss=decimal.Truncate(Math.Clamp(before,0,target.CurrentHp));
        var newHpLoss=decimal.Truncate(Math.Clamp(after,0,target.CurrentHp));
        if(target.IsEnemy && newHpLoss>oldHpLoss)
            frame.LateBonuses.Add((target,source,newHpLoss-oldHpLoss));
        else if(!target.IsEnemy && oldHpLoss>newHpLoss)
        {
            frame.Values[source]=frame.Values.GetValueOrDefault(source)+oldHpLoss-newHpLoss;
        }
        return after;
    }
    private static decimal ObserveModifyHpLostBeforeOsty(AbstractModel m,Creature t,decimal a,ValueProp p,Creature d,CardModel c,DamagePreviewTiming timing)
    {var v=m.ModifyHpLostBeforeOsty(t,a,p,d,c,timing);return timing==DamagePreviewTiming.None?ObserveHp(m,t,a,v):v;}
    private static decimal ObserveModifyHpLostBeforeOstyLate(AbstractModel m,Creature t,decimal a,ValueProp p,Creature d,CardModel c,DamagePreviewTiming timing)
    {var v=m.ModifyHpLostBeforeOstyLate(t,a,p,d,c,timing);return timing==DamagePreviewTiming.None?ObserveHp(m,t,a,v):v;}
    private static decimal ObserveModifyHpLostAfterOsty(AbstractModel m,Creature t,decimal a,ValueProp p,Creature d,CardModel c,DamagePreviewTiming timing)
    {var v=m.ModifyHpLostAfterOsty(t,a,p,d,c,timing);return timing==DamagePreviewTiming.None?ObserveHp(m,t,a,v):v;}
    private static decimal ObserveModifyHpLostAfterOstyLate(AbstractModel m,Creature t,decimal a,ValueProp p,Creature d,CardModel c,DamagePreviewTiming timing)
    {var v=m.ModifyHpLostAfterOstyLate(t,a,p,d,c,timing);return timing==DamagePreviewTiming.None?ObserveHp(m,t,a,v):v;}
}

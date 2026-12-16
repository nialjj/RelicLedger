// The game supplies CardModel objects. Only the size of the returned collection
// matters here, so these tests do not construct or play any cards.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using RelicLedger.Game;
using RelicLedger.Core;

public static partial class IntegrationSmoke
{
    private static Task<IEnumerable<CardModel>> DrawTask(Player player, bool normal, Task<IEnumerable<CardModel>> original)
    {
        object?[] args={player,normal,null};
        Observer("DrawPrefix",args);
        object?[] result={original,args[2]};
        Observer("DrawPostfix",result);
        return (Task<IEnumerable<CardModel>>)result[0]!;
    }

    private static void DrawCases(Ledger ledger, RelicSource source, Player player)
    {
        EventPatches.ResetCombat();
        var other=source with { OwnerId="1" };
        var a=Blank<SmokePower>(); a.DrawBonus=2;
        var b=Blank<SmokePower>(); b.DrawBonus=1;
        var unowned=Blank<SmokePower>(); unowned.DrawBonus=1;
        EventPatches.ObservePower(a,0,1,source);
        EventPatches.ObservePower(b,0,1,other);
        var combat=DispatchProxy.Create<ICombatState,SmokeStateProxy>();
        void Plan(params SmokePower[] models)
        {
            ((SmokeStateProxy)(object)combat).Listeners=models;
            var args=new object?[]{combat,player,5m,null};
            var requested=AccessTools.Method(typeof(Hook),"ModifyHandDraw").Invoke(null,args);
            Check((decimal)requested! == 5 + models.Sum(p=>p.DrawBonus),"Draw count was changed");
        }
        void Draw(int count,bool normal=true)
        {
            IEnumerable<CardModel> cards=new CardModel[count];
            var result=DrawTask(player,normal,Task.FromResult(cards)).GetAwaiter().GetResult();
            Check(ReferenceEquals(cards,result),"Game lost its original drawn card collection");
        }
        decimal Drawn(RelicSource owner)=>Totals(ledger,owner).CardsDrawn;
        var start=Drawn(source);
        Active.Value=null;
        var pcs=Blank<PlayerCombatState>();
        var pile=Blank<CardPile>();
        var opening=Enumerable.Range(0,6).Select(_=>
        {
            var card=Blank<StrikeIronclad>();
            Set(card,"_keywords",new HashSet<CardKeyword>{CardKeyword.Innate});
            return (CardModel)card;
        }).ToList();
        Set(pile,"_cards",opening);
        Set(pcs,"<DrawPile>k__BackingField",pile);
        Set(pcs,"<TurnNumber>k__BackingField",1);
        Set(player,"<PlayerCombatState>k__BackingField",pcs);
        Plan(a);
        Draw(7);
        Check(Drawn(source)==start+1,"Opening Innate minimum was credited to relic");
        Set(pcs,"<TurnNumber>k__BackingField",2);
        Plan(a);
        Draw(7);
        Check(Drawn(source)==start+3,"Opening minimum applied to later hand draw");
        start=Drawn(source);
        Plan(a,unowned);
        Draw(6);
        Check(Drawn(source)==start,"Power's sixth draw credited to relic with hand capped at six");
        Plan(a,unowned);
        Draw(7);
        Check(Drawn(source)==start+1,"Seventh card should credit exactly one bonus draw");
        Plan(a,b);
        Draw(6);
        Check(Drawn(source)==start+1+2m/3 && Drawn(other)==1m/3,"Two bonuses did not share one remaining draw");
        start=Drawn(source);
        Draw(8);
        Check(Drawn(source)==start,"Draw plan applied more than once");
        Plan(a);
        Draw(0);
        Check(Drawn(source)==start,"Prevented draws got credit");
        unowned.DrawBonus=-2;
        Plan(a,unowned);
        Draw(5);
        Check(Drawn(source)==start+2,"Draw penalty failed to reduce baseline");
        Active.Value=source;
        var energy=Totals(ledger,source).Energy;
        Set(pcs,"_energy",999999998);
        Call(pcs,"GainEnergy",4m);
        Call(pcs,"GainEnergy",4m);
        Check(pcs.Energy==999999999 && Totals(ledger,source).Energy==energy+1,"Energy cap was ignored");
        Draw(0,false);
        Draw(2,false);
        Check(Drawn(source)==start+4,"Direct draw did not use actual returned cards");
        var fault=new InvalidOperationException("synthetic draw fault");
        var failed=DrawTask(player,false,Task.FromException<IEnumerable<CardModel>>(fault));
        Check(failed.IsFaulted && ReferenceEquals(failed.Exception!.InnerException,fault),"Draw exception changed");
        var canceled=DrawTask(player,false,Task.FromCanceled<IEnumerable<CardModel>>(new System.Threading.CancellationToken(true)));
        Check(canceled.IsCanceled && Drawn(source)==start+4,"Canceled draw credited or swallowed");
        var gate=new TaskCompletionSource<IEnumerable<CardModel>>();
        var pending=DrawTask(player,false,gate.Task);
        var reload=Ledger.Restore(ledger.Snapshot());
        AccessTools.PropertySetter(typeof(Tracker),"Current").Invoke(null,new object[]{reload});
        try
        {
            gate.SetResult(new CardModel[4]);
            pending.GetAwaiter().GetResult();
            Check(Totals(reload,source).CardsDrawn==start+4 && Drawn(source)==start+4,"Late draw crossed reload");
        }
        finally
        {
            Active.Value=null;
            AccessTools.PropertySetter(typeof(Tracker),"Current").Invoke(null,new object[]{ledger});
        }
        Console.WriteLine("PASS: capped, mixed, split, repeated, prevented, reduced, direct, failed, canceled and stale draws.");
    }

    private static void ExtraDamageCases(Ledger ledger,RelicSource source,Creature enemy,Creature ally)
    {
        EventPatches.ResetCombat();
        var power=Blank<SmokePower>();
        EventPatches.ObservePower(power,0,1,source);
        var before=Totals(ledger,source);
        var args=new object?[]{null};
        Observer("DamagePrefix",args);
        static DamageResult Hit(Creature target,int amount)
        {
            var hit=new DamageResult(target,(ValueProp)0);
            AccessTools.PropertySetter(typeof(DamageResult),"UnblockedDamage").Invoke(hit,new object[]{amount});
            return hit;
        }
        void Calculate(Creature target,decimal amount,decimal factor,decimal nestedDelta=0)
        {
            var allow=new object?[]{MegaCrit.Sts2.Core.Entities.Cards.CardPreviewMode.None,null};
            Observer("AllowPrefix",allow);
            var calc=new object?[]{target,amount,null};
            Observer("MathPrefix",calc);
            try
            {
                // Inject the observed nested delta without creating canonical
                // relics, which would require the native game database.
                if(nestedDelta!=0)
                {
                    var local=AccessTools.Field(typeof(EventPatches),"MathFrame").GetValue(null)!;
                    var frame=AccessTools.PropertyGetter(local.GetType(),"Value").Invoke(local,null)!;
                    Set(frame,"NestedMultiplier",(source,nestedDelta));
                }
                Observer("ObserveMultiplier",nestedDelta==0 ? power : Blank<SmokePower>(),amount,factor);
                Observer("MathPostfix",amount*factor);
            }
            finally
            {
                Observer("MathFinalizer",null,calc[2]);
                Observer("AllowFinalizer",null,allow[1]);
            }
        }
        try
        {
            Set(enemy,"_currentHp",4);
            var hit=new DamageResults {original=Hit(enemy,4)};
            var state=new object?[]{DamagePreviewTiming.None,null};
            Observer("ResultsPrefix",state);
            Observer("ObserveHp",power,enemy,2m,5m);
            Observer("ResultsPostfix",hit);
            Observer("ResultsFinalizer",null,state[1]);
            Check(Totals(ledger,source).BonusDamage==before.BonusDamage,"Unapplied late bonus counted");
            Observer("ApplyPrefix",hit);
            Observer("ApplyPrefix",hit);
            Check(Totals(ledger,source).BonusDamage==before.BonusDamage+2,"Late bonus exceeded remaining HP or counted twice");

            Set(enemy,"_currentHp",30);
            Calculate(enemy,12,1.75m,.25m);
            Calculate(ally,20,.6m,-.15m);
            Observer("ApplyPrefix",new DamageResults { original=Hit(ally,12) });
            Check(Totals(ledger,source).DamageReduced==before.DamageReduced+3,"Nested Weak modifier claimed the base power");
            Observer("ApplyPrefix",new DamageResults { original=Hit(enemy,21) });
            Check(Totals(ledger,source).BonusDamage==before.BonusDamage+5,"Nested Vulnerable modifier claimed the base power");
            Calculate(ally,10,.5m);
            Observer("ApplyPrefix",new DamageResults { original=Hit(ally,5) });
            Check(Totals(ledger,source).DamageReduced==before.DamageReduced+8,"Incoming reduction missing");

            Calculate(enemy,5,2);
            Calculate(enemy,5,2);
            Observer("ApplyPrefix",new DamageResults {original=Hit(enemy,0)});
            Check(Totals(ledger,source).BonusDamage==before.BonusDamage+5,"Fully blocked hit earned bonus damage");
            Set(enemy,"_currentHp",4);
            Observer("ApplyPrefix",new DamageResults {original=Hit(enemy,3),unblockedRedirect=Hit(enemy,3)});
            Check(Totals(ledger,source).BonusDamage==before.BonusDamage+7,"Redirects counted the same HP twice");
            Active.Value=source;
            Call(ally,"HealInternal",10m);
            Call(ally,"LoseHpInternal",1m,false);
            Call(enemy,"HealInternal",10m);
            Active.Value=null;
            Check(Totals(ledger,source).Damage==before.Damage && Totals(ledger,source).Healing==before.Healing,
                "Full-HP healing, self-damage or enemy healing was credited");
            Console.WriteLine("PASS: late HP bonuses, incoming and nested multipliers, blocked damage, redirects and target filtering.");
        }
        finally { Observer("DamageFinalizer",null,args[0]); }
    }
}

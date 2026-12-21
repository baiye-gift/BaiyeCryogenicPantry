using System;
using System.Collections.Generic;
using System.Linq;
using Baiye.CryogenicPantry.Core;
using Klei.AI;
using KSerialization;
using UnityEngine;

namespace Baiye.CryogenicPantry
{
    public sealed class PantryDrinkEntities : IMultiEntityConfig
    {
        public List<GameObject> CreatePrefabs()
        {
            var list=new List<GameObject>();
            foreach(var r in DrinkRecipes.All)
            {
                if(!r.RegisterItemPrefab)continue;
                var go=EntityTemplates.CreateLooseEntity(r.Id,PantryText.T(r.Chinese,r.English),
                    PantryText.T("休闲时在保鲜柜前饮用；每瓶实际消耗后生效。","Consumed at a pantry during recreation. Effects require an actual serving."),
                    r.Mass,false,Assets.GetAnim(r.ItemAnimation),r.ItemClip,Grid.SceneLayer.Front,EntityTemplates.CollisionShape.RECTANGLE,.3f,.5f,true,
                    element:SimHashes.Creature,additionalTags:new List<Tag>{new Tag("BaiyePantryDrink"),GameTags.MiscPickupable});
                go.AddOrGetDef<Rottable.Def>().spoilTime=4800;go.AddOrGetDef<Rottable.Def>().staleTime=2400;
                list.Add(go);
            }
            return list;
        }
        public void OnPrefabInit(GameObject inst) { }
        public void OnSpawn(GameObject inst) { }
    }
    internal static class PantryEffects
    {
        public const string Cooldown="BaiyeRecentlyDrank", Crash="BaiyeEnergyLow";
        public static void Register()
        {
            Add("BaiyeCoolBubbles","清凉气泡","Cool Bubbles",300,new[]{Mod("QualityOfLife",1),Mod("StressDelta",-5f/600)});
            Add("BaiyeFruitSatisfaction","果味满足","Fruit Satisfaction",450,new[]{Mod("QualityOfLife",3),Mod("StressDelta",-10f/600)});
            Add("BaiyeSpicyFocus","辛辣提神","Spicy Focus",300,new[]{Mod("Athletics",2),Mod("Machinery",2)});
            Add("BaiyeEnergyRush","高度亢奋","Energy Rush",180,new[]{Mod("Machinery",3),Mod("Construction",3),Mod("Digging",3),Mod("Athletics",3)});
            Add(Crash,"能量低谷","Energy Low",90,new[]{Mod("Machinery",-1),Mod("Athletics",-1)});
            Add(Cooldown,"已饮用冰饮","Recently Drank",300,Array.Empty<AttributeModifier>());
        }
        static AttributeModifier Mod(string id,float value)=>new AttributeModifier(id,value,PantryText.T("气调保鲜柜饮料","Pantry beverage"));
        static void Add(string id,string zh,string en,float duration,AttributeModifier[] mods)
        {
            if(Db.Get().effects.TryGet(id)!=null)return;
            string name=PantryText.T(zh,en);
            Strings.Add("STRINGS.DUPLICANTS.MODIFIERS."+id.ToUpperInvariant()+".NAME",name);
            string desc=id=="BaiyeEnergyRush"?PantryText.T("短时提升工作属性；结束后进入 90 秒能量低谷。","Short skill boost followed by a 90-second energy low."):PantryText.T("保鲜柜冰饮带来的暂时效果；同类饮料不叠加。","Temporary pantry drink effect. Repeated drinks do not stack.");
            Strings.Add("STRINGS.DUPLICANTS.MODIFIERS."+id.ToUpperInvariant()+".DESCRIPTION",desc);
            var e=new Effect(id,name,desc,duration,true,true,id==Crash);foreach(var m in mods)e.Add(m);Db.Get().effects.Add(e);
        }
    }
    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class PantryAfterEffect : KMonoBehaviour, ISaveLoadable, ISim1000ms
    {
        [Serialize] public bool AwaitingLow;
        public void Sim1000ms(float dt)
        {
            if(!AwaitingLow)return;var effects=GetComponent<Effects>();if(effects==null||effects.HasEffect("BaiyeEnergyRush"))return;
            AwaitingLow=false;effects.Add(PantryEffects.Crash,true);
        }
    }
    [HarmonyLib.HarmonyPatch(typeof(MinionConfig),"CreatePrefab")]
    internal static class PantryMinionEffect
    {
        static void Postfix(GameObject __result){__result.AddOrGet<PantryAfterEffect>();}
    }
    [HarmonyLib.HarmonyPatch(typeof(BionicMinionConfig),"CreatePrefab")]
    internal static class PantryBionicEffect
    {
        static void Postfix(GameObject __result){__result.AddOrGet<PantryAfterEffect>();}
    }
    public sealed class PantryDrinkWorkable : Workable, IWorkerPrioritizable
    {
        PantryBuilding pantry;
        Chore chore;
        DrinkRecipe serving;
        public const float DrinkSeconds=15f;
        public static int RecreationPriority=>TUNING.RELAXATION.PRIORITY.TIER3;
        bool busy, consumed;
        float nextProbe;
        string lastState,probe;
        void Trace(string state)
        {
            if(state==lastState)return;
            lastState=state;
            Debug.Log($"[BaiyeCryogenicPantry] drink cell={Grid.PosToCell(this)} {state}");
        }
        // Navigation samples are only collected with the drinks tab open.
        // A reachable worker may still be working, eating or on a different schedule.
        public string Describe()
        {
            if(pantry==null||!pantry.Ready)return PantryText.T("初始化中","Initializing");
            if(busy&&serving!=null)return PantryText.T("正在饮用 · ","Drinking · ")+PantryText.T(serving.Chinese,serving.English);
            if(!pantry.Working)return PantryText.T("饮用暂停 · ","Paused · ")+pantry.StopReason;
            if(!HasServing())return PantryText.T("等待成品入库","Waiting for a bottle");
            if(chore==null||chore.isComplete)return PantryText.T("可供饮用 · 等待派单","Available · preparing chore");
            if(chore.driver!=null){Trace("assigned");return PantryText.T("已接单 · 正在前往","On the way");}
            if(Time.unscaledTime>=nextProbe || probe==null)
            {
                nextProbe=Time.unscaledTime+5f;
                int tested=0,reachable=0,eligible=0;
                foreach(var dupe in Components.LiveMinionIdentities.Items)
                {
                    if(dupe==null || dupe.GetMyWorldId()!=this.GetMyWorldId())continue;
                    var nav=dupe.GetComponent<Navigator>();
                    var worker=dupe.GetComponent<WorkerBase>();
                    if(nav==null||worker==null)continue;
                    tested++;
                    if(!nav.CanReach(this))continue;
                    reachable++;
                    if(GetWorkerPriority(worker,out _))eligible++;
                }
                Trace($"waiting tested={tested} reachable={reachable} eligibleBeforeSchedule={eligible}");
                probe=tested==0?PantryText.T("等待本星球复制人","Waiting for duplicants"):
                    reachable==0?PantryText.T("未找到可达柜前的复制人","No reachable duplicant"):
                    eligible==0?PantryText.T("可达人员暂不能饮用","No eligible drinker"):
                    PantryText.T("可供饮用 · 等待休闲中的复制人","Ready · waiting for recreation");
            }
            return probe;
        }
        bool HasServing()=>DrinkRecipes.All.Any(r=>pantry.Servings(r)>=1-.00001f);
        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();SetWorkTime(DrinkSeconds);showProgressBar=true;resetProgressOnStop=true;synchronizeAnims=false;
            SetReportType(ReportManager.ReportType.PersonalTime);
            overrideAnims=new[]{Assets.GetAnim("anim_interacts_sodamaker_kanim")};SetOffsets(new[]{new CellOffset(1,0)});
        }
        protected override void OnSpawn(){base.OnSpawn();pantry=GetComponent<PantryBuilding>();}
        public override AnimInfo GetAnim(WorkerBase worker)
        {
            overrideAnims=new[]{Assets.GetAnim(worker.PrefabID()==BionicMinionConfig.ID?"anim_bionic_interacts_sodamaker_kanim":"anim_interacts_sodamaker_kanim")};
            return base.GetAnim(worker);
        }
        public void RefreshChore()
        {
            if(pantry==null||!pantry.Ready)return;
            bool available=pantry.Working&&HasServing();
            if(!available&&!busy&&chore!=null){chore.Cancel("No drink available");chore=null;probe=null;Trace("cancelled: no stock or offline");}
            if(available&&!busy&&(chore==null||chore.isComplete))
            {
                var c=new WorkChore<PantryDrinkWorkable>(Db.Get().ChoreTypes.Relax,this,null,true,null,null,null,false,Db.Get().ScheduleBlockTypes.Recreation,false,true,null,false,true,false,PriorityScreen.PriorityClass.high);
                c.AddPrecondition(ChorePreconditions.instance.CanDoWorkerPrioritizable,this);chore=c;probe=null;Trace("posted recreation chore");
            }
        }
        public bool GetWorkerPriority(WorkerBase worker,out int priority)
        {
            priority=RecreationPriority;var effects=worker.GetComponent<Effects>();
            return pantry!=null&&pantry.Working&&effects!=null&&!effects.HasEffect(PantryEffects.Cooldown)&&!effects.HasEffect(PantryEffects.Crash)&&!effects.HasEffect("BaiyeEnergyRush");
        }
        protected override void OnStartWork(WorkerBase worker){busy=true;consumed=false;serving=pantry.ReserveServing();Trace(serving==null?"reservation failed":"started "+serving.Id);}
        protected override bool OnWorkTick(WorkerBase worker,float dt)
        {
            if(serving==null||!pantry.Working||pantry.Serving.GetMassAvailable(new Tag(serving.Id))+.00001f<serving.Mass)
            {chore?.Cancel("Drink interrupted");return false;}return false;
        }
        protected override void OnCompleteWork(WorkerBase worker)
        {
            if(serving==null||!pantry.Working||pantry.Serving.GetMassAvailable(new Tag(serving.Id))+.00001f<serving.Mass)return;
            pantry.Serving.ConsumeAndGetDisease(new Tag(serving.Id),serving.Mass,out float used,out var disease,out float temperature);
            if(used+.00001f<serving.Mass)return;
            consumed=true;Trace("consumed "+serving.Id);
            var exposure=worker.GetSMI<GermExposureMonitor.Instance>();exposure?.TryInjectDisease(disease.idx,disease.count,new Tag(serving.Id),Sickness.InfectionVector.Digestion);
            var effects=worker.GetComponent<Effects>();foreach(var r in DrinkRecipes.All)effects.Remove(r.Effect);
            effects.Add(serving.Effect,true);effects.Add(PantryEffects.Cooldown,true);
            if(serving.Id=="BaiyeEnergySoda")worker.gameObject.AddOrGet<PantryAfterEffect>().AwaitingLow=true;
        }
        protected override void OnStopWork(WorkerBase worker)
        {
            if(!consumed)Trace("interrupted: returning serving");
            pantry?.ReturnServing();serving=null;busy=false;probe=null;
            // A stopped worker may leave a reusable chore. Refresh only replaces a completed one.
        }
        protected override void OnCleanUp(){chore?.Cancel("Pantry removed");chore=null;base.OnCleanUp();}
    }
}

using System;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using Baiye.CryogenicPantry.Core;
using HarmonyLib;
using KMod;
using UnityEngine;

namespace Baiye.CryogenicPantry
{
    public sealed class PantryMod : UserMod2
    {
        public override void OnLoad(Harmony harmony) { base.OnLoad(harmony); PantryText.Register(); }
    }
    public static class PantryText
    {
        public static string T(string zh, string en) => Localization.GetLocale()?.Code?.StartsWith("zh") != false ? zh : en;
        public static void Register()
        {
            string key = "STRINGS.BUILDINGS.PREFABS." + PantryConfig.ID.ToUpperInvariant();
            Strings.Add(key + ".NAME", T("恒温气调保鲜柜", "Atmosphere-Controlled Cryogenic Pantry"));
            Strings.Add(key + ".DESC", T("深冻与无菌气氛可防腐，不能杀菌。", "Deep freezing in sterile gas prevents spoilage but does not kill germs."));
            Strings.Add(key + ".EFFECT", T("食品 500 kg、饮料 50 kg、水 20 kg、气体 2 kg。通电并输入 ≤50°C 的无菌气体，目标 −22°C。", "Food 500 kg, drinks 50 kg, water 20 kg, gas 2 kg. Supply power and sterile gas at or below 50°C. Target -22°C."));
            foreach (var r in DrinkRecipes.All)
            {
                Strings.Add("STRINGS.MISC.TAGS." + r.Id.ToUpperInvariant(), T(r.Chinese, r.English));
                Strings.Add("STRINGS.ITEMS.FOOD." + r.Id.ToUpperInvariant() + ".NAME", T(r.Chinese,r.English));
                Strings.Add("STRINGS.ITEMS.FOOD." + r.Id.ToUpperInvariant() + ".DESC", T("保鲜柜加工的瓶装冰饮；每瓶质量 1 kg。存于饮料仓，休闲时在柜前饮用，实际消耗后生效。", "A bottled iced serving made by the pantry. Stored in its drink chamber and consumed there during recreation."));
            }
        }
    }
    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    internal static class PantryRegistration
    {
        static void Postfix()
        {
            PantryText.Register(); ModUtil.AddBuildingToPlanScreen((HashedString)"Food", PantryConfig.ID);
            var tech = Db.Get().Techs.Get("LiquidTemperature");
            if (tech != null && !tech.unlockedItemIDs.Contains(PantryConfig.ID)) tech.unlockedItemIDs.Add(PantryConfig.ID);
            PantryEffects.Register();
        }
    }
    // Observe actual power debits, including partial supply, without changing vanilla circuits.
    [HarmonyPatch(typeof(CircuitManager), nameof(CircuitManager.Sim200msLast))]
    internal static class PantryPowerTick
    {
        static void Prefix(float dt, float ___elapsedTime, out bool __state)
        { __state = dt > 0 && ___elapsedTime + dt >= .2f; if (__state) foreach (var b in PantryBuilding.GetLiveSnapshot()) if (b != null && b.Ready) b.PreparePower(.2f); }
        static void Postfix(bool __state)
        { if (__state) foreach (var b in PantryBuilding.GetLiveSnapshot()) if (b != null && b.Ready) b.SettlePower(.2f); }
    }
    [HarmonyPatch]
    internal static class PantryPayment
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CircuitManager), "PowerFromGenerator");
            yield return AccessTools.Method(typeof(CircuitManager), "PowerFromBatteries");
        }
        static void Prefix(float joules_needed, out float __state) { __state = joules_needed; }
        static void Postfix(IEnergyConsumer c, float __result, float __state)
        {
            var consumer = c as EnergyConsumer;
            if (consumer != null && PantryBuilding.Live.TryGetValue(consumer.GetInstanceID(), out var b) && b.Ready)
                b.PaidJoules += Math.Max(0, __state - __result);
        }
    }
    [HarmonyPatch(typeof(Rottable), nameof(Rottable.AtmosphereQuality))]
    internal static class PantryAtmosphere
    {
        static bool Prefix(IRottable rottable, ref Rottable.RotAtmosphereQuality __result)
        {
            var b = PantryBuilding.Owner(rottable?.gameObject);
            if (b == null) return true;
            __result = b.Sterile ? Rottable.RotAtmosphereQuality.Sterilizing : Rottable.RotAtmosphereQuality.Normal;
            return false;
        }
    }
    [HarmonyPatch(typeof(Rottable), nameof(Rottable.RefrigerationLevel))]
    internal static class PantryTemperature
    {
        static bool Prefix(IRottable rottable, ref Rottable.RotRefrigerationLevel __result)
        {
            var b = PantryBuilding.Owner(rottable?.gameObject);
            if (b == null) return true;
            double t = rottable.gameObject.GetComponent<PrimaryElement>().Temperature;
            __result = t < rottable.PreserveTemperature ? Rottable.RotRefrigerationLevel.Frozen :
                t < rottable.RotTemperature ? Rottable.RotRefrigerationLevel.Refrigerated : Rottable.RotRefrigerationLevel.Normal;
            return false;
        }
    }
    [HarmonyPatch(typeof(Storage), "OnQueueDestroyObject")]
    internal static class PantryDestroying
    {
        static void Prefix(Storage __instance) { __instance.GetComponent<PantryBuilding>()?.MarkDestroyed(); }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using RelicLedger.Core;

namespace RelicLedger.Game;

/// <summary>
/// ExecutionContext carries a relic's source through its awaited commands. Restoring the
/// caller's AsyncLocal in a Harmony finalizer does not change contexts already captured by
/// the async method. There is no global "last relic" stamp and no Task continuation race.
/// </summary>
internal static class EffectScopes
{
    private static readonly AsyncLocal<RelicSource?> Active = new();
    private static readonly AsyncLocal<PlatingPower?> Plating = new();
    private static readonly AsyncLocal<RelicSource?> Orb = new();
    internal readonly record struct Scope(RelicSource? Source, PlatingPower? Plating, RelicSource? Orb);
    private static readonly Dictionary<short, OpCode> Opcodes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.FieldType == typeof(OpCode))
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    public static RelicSource? Current => Active.Value;
    public static PlatingPower? CurrentPlating => Plating.Value;
    public static RelicSource? CurrentOrb => Orb.Value;

    internal static Scope EnterOrb(RelicSource? source)
    {
        var prior = new Scope(Active.Value, Plating.Value, Orb.Value);
        Active.Value = source;
        Plating.Value = null;
        Orb.Value = source;
        return prior;
    }

    public static int Install(Harmony harmony)
    {
        var count = 0;
        var powerCount = 0;
        var skipped = new List<string>();
        foreach (var type in GameTypes().Where(t => !t.IsAbstract &&
                     (typeof(RelicModel).IsAssignableFrom(t) || typeof(PowerModel).IsAssignableFrom(t))))
        {
            foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public |
                                                   BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (!IsCallback(method) || !ReachesEffect(method, type, new HashSet<MethodBase>())) continue;
                try
                {
                    harmony.Patch(method,
                        prefix: new HarmonyMethod(typeof(EffectScopes), nameof(RelicPrefix)),
                        finalizer: new HarmonyMethod(typeof(EffectScopes), nameof(Restore)));
                    count++;
                    if (typeof(PowerModel).IsAssignableFrom(type)) powerCount++;
                }
                catch (Exception ex) { skipped.Add($"{type.Name}.{method.Name}: {ex.GetType().Name}"); }
            }
        }

        // A command can dispatch powers/cards/relics while it is executing. A new event
        // starts without the initiating relic's ownership; the called relic sets its own.
        // This stops a relic's block grant from also claiming Juggernaut's damage, for example.
        var boundaries = typeof(Hook).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Where(IsCallback)
            .Concat(new[]
            {
                AccessTools.DeclaredMethod(typeof(CardModel), "OnPlayWrapper"),
                AccessTools.DeclaredMethod(typeof(PotionModel), "OnUseWrapper"),
                AccessTools.DeclaredMethod(typeof(MonsterModel), "PerformMove")
            }.OfType<MethodInfo>())
            .Distinct();
        var boundaryCount = 0;
        foreach (var method in boundaries)
        {
            try
            {
                harmony.Patch(method,
                    prefix: new HarmonyMethod(typeof(EffectScopes), nameof(ClearPrefix)),
                    finalizer: new HarmonyMethod(typeof(EffectScopes), nameof(Restore)));
                boundaryCount++;
            }
            catch (Exception ex) { skipped.Add($"boundary {method.Name}: {ex.GetType().Name}"); }
        }
        Tracker.Log($"Attribution scopes: {count - powerCount} relic callbacks, {powerCount} power callbacks, {boundaryCount} nested event boundaries.");
        if (skipped.Count > 0) Tracker.Log("Attribution scope failures: " + string.Join("; ", skipped));
        return count;
    }

    private static bool IsCallback(MethodInfo method) =>
        !method.IsAbstract && !method.ContainsGenericParameters &&
        typeof(Task).IsAssignableFrom(method.ReturnType) &&
        (method.Name.StartsWith("Before", StringComparison.Ordinal) ||
         method.Name.StartsWith("After", StringComparison.Ordinal));

    private static void RelicPrefix(AbstractModel __instance, out Scope __state)
    {
        __state = new(Active.Value, Plating.Value, Orb.Value);
        Orb.Value = null;
        // A merged Plating grant has no single owner. Retain its identity across
        // the command so its actual block can be divided by stack provenance.
        Plating.Value = __instance as PlatingPower;
        try
        {
            // A stacked power is attributed only while its entire current amount has
            // one known relic source. Mixed or pre-existing stacks return no source.
            Active.Value = __instance switch
            {
                RelicModel relic => Tracker.Source(relic),
                PowerModel power => EventPatches.PowerSource(power),
                _ => null
            };
        }
        catch { Active.Value = null; }
    }

    private static void ClearPrefix(out Scope __state)
    {
        __state = new(Active.Value, Plating.Value, Orb.Value);
        Active.Value = null;
        Plating.Value = null;
        Orb.Value = null;
    }

    internal static Exception? Restore(Exception? __exception, Scope __state)
    {
        Active.Value = __state.Source;
        Plating.Value = __state.Plating;
        Orb.Value = __state.Orb;
        return __exception;
    }

    private static IEnumerable<Type> GameTypes()
    {
        try { return typeof(RelicModel).Assembly.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { return ex.Types.OfType<Type>(); }
    }

    // Follow only this relic's helpers and compiler-generated state machines. We inspect
    // every callback but only patch those whose call graph reaches a command or Flash.
    // This avoids patching hundreds of irrelevant model hooks or every MoveNext method.
    private static bool ReachesEffect(MethodBase method, Type relicType, HashSet<MethodBase> visited)
    {
        if (!visited.Add(method)) return false;
        try
        {
            var asyncType = method.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType;
            var moveNext = asyncType?.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (moveNext != null && ReachesEffect(moveNext, relicType, visited)) return true;
            foreach (var called in CalledMethods(method))
            {
                if (called.DeclaringType?.Namespace?.StartsWith("MegaCrit.Sts2.Core.Commands", StringComparison.Ordinal) == true)
                    return true;
                if (called.Name == "Flash" && called.DeclaringType != null &&
                    typeof(RelicModel).IsAssignableFrom(called.DeclaringType)) return true;
                if (BelongsTo(called.DeclaringType, relicType) && ReachesEffect(called, relicType, visited)) return true;
            }
        }
        catch (Exception ex) { Tracker.Log($"Cannot inspect {method.DeclaringType?.Name}.{method.Name}: {ex.GetType().Name}"); }
        return false;
    }

    private static bool BelongsTo(Type? candidate, Type owner)
    {
        while (candidate != null)
        {
            if (candidate == owner) return true;
            candidate = candidate.DeclaringType;
        }
        return false;
    }

    private static IEnumerable<MethodBase> CalledMethods(MethodBase method)
    {
        var bytes = method.GetMethodBody()?.GetILAsByteArray();
        if (bytes == null) yield break;
        for (var at = 0; at < bytes.Length;)
        {
            short value = bytes[at++];
            if (value == 0xfe) value = unchecked((short)(0xfe00 | bytes[at++]));
            if (!Opcodes.TryGetValue(value, out var op)) yield break;
            if (op.OperandType == OperandType.InlineMethod && at + 4 <= bytes.Length)
            {
                MethodBase? called = null;
                try
                {
                    called = method.Module.ResolveMethod(BitConverter.ToInt32(bytes, at),
                        method.DeclaringType?.GetGenericArguments(),
                        method is MethodInfo info ? info.GetGenericArguments() : null);
                }
                catch { /* An unresolvable external generic token is not a scope target. */ }
                if (called != null) yield return called;
            }
            var size = op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(bytes, at),
                _ => 4
            };
            at += size;
        }
    }
}

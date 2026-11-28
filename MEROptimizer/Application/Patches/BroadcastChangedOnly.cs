using System;
using System.Collections.Generic;
using HarmonyLib;
using Mirror;
using UnityEngine;
using Log = Exiled.API.Features.Log;

namespace MEROptimizer.MEROptimizer.Application.Patches;

/// <summary>Режим рассылки состояния объектов Mirror.</summary>
public enum BroadcastMode
{
    /// <summary>Как в игре: на каждое соединение перебираются все наблюдаемые объекты.</summary>
    Off,

    /// <summary>Один проход по заспавненным объектам за кадр, на соединение — только изменившиеся.</summary>
    On,

    /// <summary>Рассылает игра, а патч по очереди сверяет с ней свой список для части соединений и считает расхождения.</summary>
    Verify,
}

/// <summary>
/// Рассылка Mirror только изменившихся объектов. Игра в NetworkServer.BroadcastToConnection на каждое соединение перебирает
/// все наблюдаемые объекты (в SL — все заспавненные), хотя изменилась за кадр малая их часть. Здесь сериализация (кэш Mirror
/// по кадру) делается один раз за кадр, а соединению отправляются те же EntityStateMessage только по изменившимся объектам.
/// </summary>
[HarmonyPatch(typeof(NetworkServer), "BroadcastToConnection")]
public static class BroadcastChangedOnly
{
    private const int VerifyStride = 8;
    private const int MaxMismatchLogs = 20;

    // internal-метод Mirror: прямой вызов из сборки, собранной против Mirror-Publicized, на сервере даёт MethodAccessException.
    private static readonly Func<NetworkIdentity, int, NetworkIdentitySerialization> Serialize = CreateSerialize();

    private static readonly List<NetworkIdentity> Changed = new(1024);
    private static readonly HashSet<uint> Expected = new();
    private static int _frame = -1;
    private static int _mismatchLogs;

    /// <summary>Текущий режим; меняется конфигом при включении плагина и командой mero.bcast.</summary>
    public static BroadcastMode Mode { get; set; } = BroadcastMode.Off;

    /// <summary>Не звать сериализацию для объектов, у которых ни один компонент не IsDirty(); меняется конфигом и командой mero.bcast skipclean.</summary>
    public static bool SkipClean { get; set; }

    /// <summary>Нашёлся ли метод сериализации Mirror; без него патч всегда пропускает работу игре.</summary>
    public static bool Available => Serialize != null;

    /// <summary>Кадров с рассылкой с последнего сброса.</summary>
    public static long Frames { get; private set; }

    /// <summary>Сумма объектов, изменившихся за кадр.</summary>
    public static long ChangedTotal { get; private set; }

    /// <summary>Сумма наблюдаемых объектов на заспавненный объект за кадр (сколько перебирала бы игра по всем соединениям).</summary>
    public static long PairsTotal { get; private set; }

    /// <summary>Сколько раз соединению отправлено состояние (режим On).</summary>
    public static long Sent { get; private set; }

    /// <summary>Сколько соединений сверено (режим Verify).</summary>
    public static long Verified { get; private set; }

    /// <summary>Сверок, где список патча не совпал со списком игры.</summary>
    public static long Mismatches { get; private set; }

    /// <summary>Обнулить счётчики.</summary>
    public static void ResetStats()
    {
        Frames = ChangedTotal = PairsTotal = Sent = Verified = Mismatches = 0;
        _mismatchLogs = 0;
    }

    /// <summary>Harmony: не ставить патч, если в этой версии игры нет нужных методов Mirror (иначе PatchAll сорвал бы включение MERO).</summary>
    public static bool Prepare() => Serialize != null && AccessTools.Method(typeof(NetworkServer), "BroadcastToConnection") != null;

    /// <summary>Harmony: false — соединение обслужено патчем, true — работает исходный метод игры.</summary>
    public static bool Prefix(NetworkConnectionToClient connection)
    {
        if (Mode == BroadcastMode.Off || Serialize == null)
            return true;

        int frame = Time.frameCount;
        if (frame != _frame && !Collect(frame))
            return true;

        if (Mode == BroadcastMode.Verify)
        {
            if ((connection.connectionId + frame) % VerifyStride == 0)
                Check(connection, frame);

            return true;
        }

        HashSet<NetworkIdentity> observing = connection.observing;
        foreach (NetworkIdentity identity in Changed)
        {
            if (identity == null || !observing.Contains(identity))
                continue;

            NetworkWriter writer = WriterFor(identity, connection, frame);
            if (writer == null)
                continue;

            connection.Send(new EntityStateMessage { netId = identity.netId, payload = writer.ToArraySegment() });
            Sent++;
        }

        return false;
    }

    private static Func<NetworkIdentity, int, NetworkIdentitySerialization> CreateSerialize()
    {
        try
        {
            return AccessTools.MethodDelegate<Func<NetworkIdentity, int, NetworkIdentitySerialization>>(
                AccessTools.Method(typeof(NetworkIdentity), "GetServerSerializationAtTick", new[] { typeof(int) }));
        }
        catch (Exception ex)
        {
            Log.Error($"[MERO] Рассылка только изменённых недоступна: нет NetworkIdentity.GetServerSerializationAtTick ({ex.Message})");
            return null;
        }
    }

    // Один раз за кадр: сериализация (её кэширует сама Mirror, дальше игра и патч берут готовое) и список изменившихся.
    // Объекты без наблюдателей игра тоже не сериализует.
    private static bool Collect(int frame)
    {
        try
        {
            _frame = frame;
            Changed.Clear();
            long pairs = 0;
            foreach (NetworkIdentity identity in NetworkServer.spawned.Values)
            {
                if (identity == null || (SkipClean && !MayHaveChanges(identity)))
                    continue;

                int observers = identity.observers.Count;
                if (observers == 0)
                    continue;

                pairs += observers;
                NetworkIdentitySerialization state = Serialize(identity, frame);
                if (state.ownerWriter.Position > 0 || state.observersWriter.Position > 0)
                    Changed.Add(identity);
            }

            if (SkipClean)
                pairs = ObservingPairs();

            Frames++;
            ChangedTotal += Changed.Count;
            PairsTotal += pairs;
            return true;
        }
        catch (Exception ex)
        {
            // Список за кадр не собран — рассылку до конца кадра делает игра (кэш Mirror даст ей то же самое), режим выключается.
            Mode = BroadcastMode.Off;
            _frame = -1;
            Log.Error($"[MERO] Рассылка только изменённых выключена: ошибка при сборе списка — {ex}");
            return false;
        }
    }

    // SerializeServer(initialState: false) строит маски только из IsDirty() компонентов: если все false, он ничего не пишет
    // и ничего не сбрасывает (ClearAllDirtyBits — лишь у записанных), так что пропуск вызова ничего не меняет в следующих кадрах.
    // IsDirty берёт время из Time.unscaledTimeAsDouble — в пределах кадра то же, что увидит сериализация игры.
    private static bool MayHaveChanges(NetworkIdentity identity)
    {
        NetworkBehaviour[] behaviours = identity.NetworkBehaviours;
        if (behaviours == null || behaviours.Length > 64)
            return true; // пусть ValidateComponents внутри сериализации сделает своё

        foreach (NetworkBehaviour behaviour in behaviours)
        {
            if (behaviour.IsDirty())
                return true;
        }

        return false;
    }

    // Пары «объект — соединение» со стороны соединений: чистые объекты при SkipClean не обходятся.
    private static long ObservingPairs()
    {
        long pairs = 0;
        foreach (NetworkConnectionToClient connection in NetworkServer.connections.Values)
            pairs += connection.observing.Count;

        return pairs;
    }

    // То же, что private NetworkServer.SerializeForConnection: владельцу — ownerWriter, остальным — observersWriter.
    private static NetworkWriter WriterFor(NetworkIdentity identity, NetworkConnectionToClient connection, int frame)
    {
        NetworkIdentitySerialization state = Serialize(identity, frame);
        NetworkWriter writer = identity.connectionToClient == connection ? state.ownerWriter : state.observersWriter;
        return writer.Position > 0 ? writer : null;
    }

    // Сверка: что отправила бы игра этому соединению (перебор observing) и что отправил бы патч (перебор изменившихся).
    private static void Check(NetworkConnectionToClient connection, int frame)
    {
        Verified++;
        Expected.Clear();
        foreach (NetworkIdentity identity in connection.observing)
        {
            if (identity != null && WriterFor(identity, connection, frame) != null)
                Expected.Add(identity.netId);
        }

        int matched = 0;
        HashSet<NetworkIdentity> observing = connection.observing;
        foreach (NetworkIdentity identity in Changed)
        {
            if (identity == null || !observing.Contains(identity) || WriterFor(identity, connection, frame) == null)
                continue;

            if (Expected.Contains(identity.netId))
            {
                matched++;
                continue;
            }

            Report(connection, $"лишний netId {identity.netId} ({identity.name})");
        }

        if (matched == Expected.Count)
            return;

        foreach (uint netId in Expected)
        {
            if (!Changed.Exists(i => i != null && i.netId == netId))
            {
                NetworkServer.spawned.TryGetValue(netId, out NetworkIdentity missing);
                Report(connection, $"пропущен netId {netId} ({(missing != null ? missing.name : "?")}, наблюдателей {(missing != null ? missing.observers.Count : -1)})");
            }
        }
    }

    private static void Report(NetworkConnectionToClient connection, string what)
    {
        Mismatches++;
        if (_mismatchLogs >= MaxMismatchLogs)
            return;

        _mismatchLogs++;
        Log.Warn($"[MERO] Сверка рассылки, соединение {connection.connectionId}: {what}");
    }
}

// MEROptimizer\Config.cs
﻿using System.Collections.Generic;
using System.ComponentModel;
using Exiled.API.Interfaces;

namespace MEROptimizer.MEROptimizer;

public sealed class Config : IConfig
{
    [Description("If the plugin is enabled or not.")]
    public bool IsEnabled { get; set; } = true;

    [Description("Displays plugin debug logs.")]
    public bool Debug { get; set; }

    [Description("\n#-------------Global Options-------------\n" +
                 "# If the primitives that will be optimized are only non collidable")]
    public bool OptimizeOnlyNonCollidable { get; set; } = false;

    [Description("Prevents group of primitives to be optimized (aka keeped server sided)\n" +
                 "# Simply name one of its empty parents with one of the entered name here and it will be excluded.")]
    public List<string> ExcludeObjects { get; set; } = [];

    [Description("\n#-------------Schematic cluster splitting options-------------\n" +
                 "# Could be quite hard to understand, more info in the plugin readme\n" +
                 "# If enabled, splits schematics into clusters of primitives to then spawn them independently per players based on their distance to the cluster")]
    public bool ClusterizeSchematic { get; set; } = true;

    [Description(
        "Prevents group of primitives to be used by the clusters. Useful for skyboxs, outer walls of buildings and giant primitives that requires to be seen from far away" +
        "# Simply name one of its empty parents with one of the entered names here and it will be excluded.")]
    public List<string> ExcludeUnspawningDistantObjects { get; set; } = [];

    [Description(
        "In units, the distance required for a cluster to spawn/unspawn its primitives to the corresponding player")]
    public float SpawnDistance { get; set; } = 50;

    [Description(
        "Adds a specific spawn distance for cluster of each entered schematics, bypassing the previously entered SpawnDistance")]
    public Dictionary<string, float> CustomSchematicSpawnDistance { get; set; } = new();
    [Description("If true, spectators will see NO optimized primitives at all. If false, uses the distance spawning logic below.")]
    public bool ShouldSpectatorsEvenSeeOptimized { get; set; } = false;

    [Description("Should spectating players be also affected by the cluster system" +
                 "If enabled, when a player spectates another, it will spawn all of the primitives that the spectated player currently sees, otherwise spectators will see all of the schematics at all time")]
    public bool ShouldSpectatorBeAffectedByDistanceSpawning { get; set; } = false;

    [Description(
        "Should tutorials be affected by the cluster system, if disabled, every tutorials will see all of the schematics at all time (useful for moderation stuff, etc)")]
    public bool ShouldTutorialsBeAffectedByDistanceSpawning { get; set; } = true;

    [Description("Minimum size of a primitive before being considered as a big one (size = (scale.x + y + z) )\n" +
                 "# Huge objects don't work with the cluster system and so they need to be excluded, prevents having to manually exclude each walls/floors of schematics\n" +
                 "# Set to zero (0) to disable it, not recommended")]
    public float MinimumSizeBeforeBeingBigPrimitive { get; set; } = 10f;

    [Description(
        "For each cluster, number of primitives that'll spawn per server frame (higher count means quicker spawn but potential freezes for clients)" +
        "If set to zero (0), each cluster will spawn its primitives instantly, 0.5 means 1 primitive each 2 frames, etc")]
    public float NumberOfPrimitivePerSpawn { get; set; } = .1f;

    [Description("\n#-----Clusters Options-----\n" +
                 "#In units, the maximum distance between a primitive and a specific cluster to be included in it, the more distance the less cluster will spawn")]
    public float MaxDistanceForPrimitiveCluster { get; set; } = 2.5f;

    [Description(
        "Maximum amount of primitive per cluster, if reached, a new cluster will spawn and be used. The less primitives per cluster the more clusters will spawn")]
    public int MaxPrimitivesPerCluster { get; set; } = 100;

    [Description("Multiplier applied to SpawnDistance to determine the unspawn distance. Prevents cluster flickering when players move back and forth near the edge. 1.0 = no hysteresis, 1.15 = 15% extra distance before unspawning")]
    public float UnspawnHysteresisMultiplier { get; set; } = 1.15f;

    [Description("\n#-----Animator Optimization Options-----\n" +
                 "# Enables optimization of animated primitives (freezes them when playing state animations defined via AnimatedStateOptimizer component)")]
    public bool AnimOptimizationEnabled { get; set; } = true;

    [Description("Выключать компонент примитива, снятого с сети (под AMERT и с детьми): он перестаёт тратить кадр на LateUpdate, коллайдер и AMERT работают как прежде. false — как раньше")]
    public bool DisableUnspawnedToys { get; set; } = false;

    [Description("Оставлять на сервере пустые группы и примитивы, под которыми есть серверные объекты (свет, текст, аниматоры, исключённые части). Иначе клиент не находит родителя, и всё поддерево у игроков пропадает. При скрытой сборке ProjectMER (hidden_build_for_optimizer) так делается всегда. false — как раньше")]
    public bool KeepParentsOfServerObjects { get; set; } = false;

    [Description("Разгрузка сервера: рассылка Mirror перебирает на каждое соединение только объекты, изменившиеся за кадр, а не все заспавненные. Игроки получают те же данные. До рестарта переключается командой mero.bcast on|off|verify. false — как раньше")]
    public bool BroadcastChangedOnly { get; set; } = false;

    [Description("Для broadcast_changed_only: не сериализовать объекты, у которых ни один сетевой компонент не помечен изменённым (Mirror всё равно ничего бы не записал). Игроки получают те же данные. До рестарта переключается командой mero.bcast skipclean on|off. false — как раньше")]
    public bool BroadcastSkipCleanObjects { get; set; } = false;
}
using System;
using CommandSystem;
using MEROptimizer.MEROptimizer.Application.Patches;

namespace MEROptimizer.MEROptimizer.Application.Commands;

/// <summary>mero.bcast on|off|verify|status|reset — режим рассылки только изменённых объектов (до рестарта; после — из конфига).</summary>
[CommandHandler(typeof(RemoteAdminCommandHandler))]
[CommandHandler(typeof(GameConsoleCommandHandler))]
public class BroadcastCmd : ICommand
{
    public string Command { get; } = "mero.bcast";

    public string[] Aliases { get; } = [];

    public string Description { get; } = "Рассылка Mirror только изменённых объектов: mero.bcast on | off | verify (сверка с игрой, рассылает игра) | skipclean [on|off] (не сериализовать чистые) | status | reset (счётчики). До рестарта, затем — broadcast_changed_only и broadcast_skip_clean_objects из конфига.";

    public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
    {
        if (sender is not ServerConsoleSender && !Misc.CheckPermission(sender, PlayerPermissions.ServerConsoleCommands))
        {
            response = "Нет прав: нужен доступ к консоли сервера.";
            return false;
        }

        string sub = arguments.Count > 0 ? arguments.Array[arguments.Offset].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "on":
            case "off":
            case "verify":
                if (!BroadcastChangedOnly.Available && sub != "off")
                {
                    response = "Недоступно: в этой версии Mirror нет NetworkIdentity.GetServerSerializationAtTick.";
                    return false;
                }

                BroadcastChangedOnly.Mode = sub == "on" ? BroadcastMode.On : sub == "verify" ? BroadcastMode.Verify : BroadcastMode.Off;
                BroadcastChangedOnly.ResetStats();
                response = "Режим рассылки: " + BroadcastChangedOnly.Mode + " (счётчики сброшены).";
                return true;
            case "skipclean":
                BroadcastChangedOnly.SkipClean = arguments.Count > 1 ? arguments.Array[arguments.Offset + 1].ToLowerInvariant() == "on" : !BroadcastChangedOnly.SkipClean;
                BroadcastChangedOnly.ResetStats();
                response = "Пропуск чистых объектов: " + (BroadcastChangedOnly.SkipClean ? "вкл." : "выкл.") + " (счётчики сброшены).";
                return true;
            case "reset":
                BroadcastChangedOnly.ResetStats();
                response = "Счётчики сброшены.";
                return true;
            case "status":
                response = Status();
                return true;
            default:
                response = "mero.bcast on | off | verify | skipclean [on|off] | status | reset";
                return false;
        }
    }

    private static string Status()
    {
        long frames = BroadcastChangedOnly.Frames;
        string avg = frames == 0
            ? "кадров с рассылкой ещё не было"
            : $"кадров {frames}: в среднем изменилось {(double)BroadcastChangedOnly.ChangedTotal / frames:0.0} объектов из пар «объект — соединение» {(double)BroadcastChangedOnly.PairsTotal / frames:0}, отправлено состояний за кадр {(double)BroadcastChangedOnly.Sent / frames:0.0}";
        return $"Режим рассылки: {BroadcastChangedOnly.Mode}{(BroadcastChangedOnly.Available ? string.Empty : " (недоступен)")}{(BroadcastChangedOnly.SkipClean ? ", без чистых объектов" : string.Empty)}; {avg}; сверено соединений {BroadcastChangedOnly.Verified}, расхождений {BroadcastChangedOnly.Mismatches}.";
    }
}

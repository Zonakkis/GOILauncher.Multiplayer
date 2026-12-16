using GOILauncher.Multiplayer.Core.Data.Constants;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Localization;

namespace GOILauncher.Multiplayer.UI;

internal static class RoomUiText
{
    public static string RoomName(RoomInfo room) =>
        room == null ? string.Empty : room.IsLobby ? L10n.Get("room.lobby_name") : room.Name;

    public static string Error(RoomError error) => error switch
    {
        RoomError.NotReady => L10n.Get("room.error.not_ready"),
        RoomError.Busy => L10n.Get("room.error.busy"),
        RoomError.RoomNotFound => L10n.Get("room.error.not_found"),
        RoomError.IncorrectPassword => L10n.Get("room.error.incorrect_password"),
        RoomError.RoomFull => L10n.Get("room.error.full"),
        RoomError.NotOwner => L10n.Get("room.error.not_owner"),
        RoomError.InvalidName => L10n.Format("room.error.invalid_name", RoomConstants.MaxNameLength),
        RoomError.InvalidCapacity => L10n.Get("room.error.invalid_capacity"),
        RoomError.InvalidPassword => L10n.Get("room.error.invalid_password"),
        RoomError.StaleMembership => L10n.Get("room.error.stale_membership"),
        _ => L10n.Get("room.error.not_allowed")
    };
}

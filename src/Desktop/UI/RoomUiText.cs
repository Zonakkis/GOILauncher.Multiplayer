using GOILauncher.Multiplayer.Core.Data.Constants;
using GOILauncher.Multiplayer.Core.Data.Models;

namespace GOILauncher.Multiplayer.UI;

internal static class RoomUiText
{
    public static string Error(RoomError error) => error switch
    {
        RoomError.NotReady => "尚未进入服务器房间，请等待连接完成。",
        RoomError.Busy => "另一个房间操作尚未完成。",
        RoomError.RoomNotFound => "房间已不存在，请刷新列表。",
        RoomError.IncorrectPassword => "房间密码不正确，请重新输入。",
        RoomError.RoomFull => "房间人数已满。",
        RoomError.NotOwner => "只有当前房主可以修改房间。",
        RoomError.InvalidName => $"房间名不能为空，且不能超过 {RoomConstants.MaxNameLength} 个字符。",
        RoomError.InvalidCapacity => "人数上限不能为负数或低于现有人数；0 表示不限。",
        RoomError.InvalidPassword => "密码无效，请检查密码设置。",
        RoomError.StaleMembership => "所在房间已变化，请重试。",
        _ => "不允许进行此房间操作。"
    };
}

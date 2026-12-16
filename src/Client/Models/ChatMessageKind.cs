namespace GOILauncher.Multiplayer.Client.Models
{
    /// <summary>
    /// 客户端聊天消息语义分类：自由文本使用 <see cref="Text"/>，
    /// 客户端本地生成的系统提示使用具体枚举值交由展示层本地化渲染。
    /// </summary>
    public enum ChatMessageKind
    {
        Text = 0,
        EnteredLobby = 1,
        EnteredRoom = 2,
        NotConnected = 3,
        PlayerJoined = 4,
        PlayerLeft = 5
    }
}

using System;

namespace GOILauncher.Multiplayer.Updating;

/// <summary>
/// 更新模块网络传输抽象：游戏内走 UnityWebRequest（主线程 Tick 轮询），测试环境可注入本地/模拟实现。
/// </summary>
internal interface IUpdateHttpClient : IDisposable
{
    void ResolveRedirectUrl(
        string url,
        int timeoutSeconds,
        Action<string> onSuccess,
        Action<string> onError);

    void GetString(
        string url,
        int timeoutSeconds,
        Action<string> onSuccess,
        Action<string> onError);

    void DownloadFile(
        string url,
        string destinationPath,
        int timeoutSeconds,
        Action<float> onProgress,
        Action onSuccess,
        Action<string> onError);

    void CancelAll();

    void Tick();
}

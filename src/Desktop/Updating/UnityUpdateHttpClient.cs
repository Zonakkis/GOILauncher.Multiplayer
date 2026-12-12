using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine.Networking;

namespace GOILauncher.Multiplayer.Updating;

/// <summary>
/// 基于 <see cref="UnityWebRequest"/> 的主线程轮询 HTTP 客户端：
/// 零额外 MonoBehaviour，自动复用系统代理与 Unity 原生 TLS 栈，大文件直接流式写盘。
/// </summary>
internal sealed class UnityUpdateHttpClient : IUpdateHttpClient
{
    private readonly string _userAgent;
    private readonly List<PendingRequest> _active = new();
    private bool _disposed;

    public UnityUpdateHttpClient(string userAgent)
    {
        _userAgent = string.IsNullOrWhiteSpace(userAgent) ? "GOILauncher.Multiplayer" : userAgent;
    }

    public void ResolveRedirectUrl(
        string url,
        int timeoutSeconds,
        Action<string> onSuccess,
        Action<string> onError)
    {
        if (_disposed)
            return;

        UnityWebRequest request = UnityWebRequest.Head(url);
        request.timeout = Math.Max(1, timeoutSeconds);
        request.SetRequestHeader("User-Agent", _userAgent);

        UnityWebRequestAsyncOperation op = request.SendWebRequest();
        _active.Add(new PendingRequest
        {
            Request = request,
            Operation = op,
            OnRedirectUrlSuccess = onSuccess,
            OnError = onError,
        });
    }

    public void GetString(
        string url,
        int timeoutSeconds,
        Action<string> onSuccess,
        Action<string> onError)
    {
        if (_disposed)
            return;

        UnityWebRequest request = UnityWebRequest.Get(url);
        request.timeout = Math.Max(1, timeoutSeconds);
        request.SetRequestHeader("User-Agent", _userAgent);
        request.SetRequestHeader("Accept", "application/vnd.github+json");

        UnityWebRequestAsyncOperation op = request.SendWebRequest();
        _active.Add(new PendingRequest
        {
            Request = request,
            Operation = op,
            OnStringSuccess = onSuccess,
            OnError = onError,
        });
    }

    public void DownloadFile(
        string url,
        string destinationPath,
        int timeoutSeconds,
        Action<float> onProgress,
        Action onSuccess,
        Action<string> onError)
    {
        if (_disposed)
            return;

        try
        {
            string parentDir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(parentDir))
                Directory.CreateDirectory(parentDir);

            if (File.Exists(destinationPath))
                File.Delete(destinationPath);
        }
        catch (Exception ex)
        {
            onError?.Invoke("创建下载文件失败: " + ex.Message);
            return;
        }

        UnityWebRequest request = new(url, UnityWebRequest.kHttpVerbGET)
        {
            downloadHandler = new DownloadHandlerFile(destinationPath) { removeFileOnAbort = true },
            timeout = Math.Max(5, timeoutSeconds),
        };
        request.SetRequestHeader("User-Agent", _userAgent);

        UnityWebRequestAsyncOperation op = request.SendWebRequest();
        _active.Add(new PendingRequest
        {
            Request = request,
            Operation = op,
            OnProgress = onProgress,
            OnFileSuccess = onSuccess,
            OnError = onError,
        });
    }

    public void Tick()
    {
        if (_active.Count == 0)
            return;

        for (int i = _active.Count - 1; i >= 0; i--)
        {
            PendingRequest item = _active[i];
            if (!item.Operation.isDone)
            {
                item.OnProgress?.Invoke(Math.Max(0f, Math.Min(1f, item.Request.downloadProgress)));
                continue;
            }

            _active.RemoveAt(i);
            CompleteRequest(item);
        }
    }

    public void CancelAll()
    {
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            PendingRequest item = _active[i];
            try
            {
                item.Request.Abort();
                item.Request.Dispose();
            }
            catch
            {
                // 忽略取消时的清理异常。
            }
        }

        _active.Clear();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        CancelAll();
    }

    private static void CompleteRequest(PendingRequest item)
    {
        try
        {
            UnityWebRequest req = item.Request;
            if (req.result != UnityWebRequest.Result.Success)
            {
                string error = FormatError(req);
                item.OnError?.Invoke(error);
                return;
            }

            item.OnProgress?.Invoke(1f);

            if (item.OnRedirectUrlSuccess != null)
            {
                item.OnRedirectUrlSuccess(req.url ?? string.Empty);
            }
            else if (item.OnStringSuccess != null)
            {
                string text = req.downloadHandler?.text ?? string.Empty;
                item.OnStringSuccess(text);
            }
            else
            {
                item.OnFileSuccess?.Invoke();
            }
        }
        finally
        {
            item.Request.Dispose();
        }
    }

    private static string FormatError(UnityWebRequest req)
    {
        if (req.responseCode == 403)
            return "GitHub API 访问受限（HTTP 403，可能触发频率限制），请稍后再试或手动前往发布页下载。";
        if (req.responseCode == 404)
            return "未找到发行版信息（HTTP 404）。";
        if (req.responseCode > 0)
            return $"网络请求失败（HTTP {req.responseCode}）: {req.error}";
        return string.IsNullOrWhiteSpace(req.error) ? "网络连接失败，请检查网络或配置镜像前缀。" : req.error;
    }

    private sealed class PendingRequest
    {
        public UnityWebRequest Request;
        public UnityWebRequestAsyncOperation Operation;
        public Action<float> OnProgress;
        public Action<string> OnRedirectUrlSuccess;
        public Action<string> OnStringSuccess;
        public Action OnFileSuccess;
        public Action<string> OnError;
    }
}

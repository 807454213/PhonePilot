using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal static class J
{
    internal static Dictionary<string, object> Obj(params object[] pairs)
    {
        var d = new Dictionary<string, object>();
        for (int i = 0; i < pairs.Length; i += 2) d.Add((string)pairs[i], pairs[i + 1]);
        return d;
    }
    internal static string Encode(object value) { return new JavaScriptSerializer { MaxJsonLength = 24000000 }.Serialize(value); }
    internal static Dictionary<string, object> Decode(string value)
    {
        return new JavaScriptSerializer { MaxJsonLength = 24000000, RecursionLimit = 64 }.DeserializeObject(value) as Dictionary<string, object>;
    }
    internal static string Str(Dictionary<string, object> d, string k)
    { object v; return d != null && d.TryGetValue(k, out v) && v is string ? (string)v : ""; }
    internal static object[] Array(Dictionary<string, object> d, string k)
    { object v; return d != null && d.TryGetValue(k, out v) ? v as object[] ?? new object[0] : new object[0]; }
}

internal sealed class ApiSettings
{
    internal string BaseUrl = "https://api.deepseek.com", Model = "deepseek-flash", Key = "";
    internal int MaxSteps = 20, MaxRequests = 20;
    internal bool ControlsOnly;
    internal bool ConfirmEach;
    internal bool PreferUi = true;
    internal static string FilePath { get { return Path.Combine(Program.AppFolder, "ai-settings.json"); } }
    internal Uri Endpoint()
    {
        Uri uri;
        if (!Uri.TryCreate(BaseUrl.Trim().TrimEnd('/'), UriKind.Absolute, out uri) || uri.Scheme != "https" ||
            !String.IsNullOrEmpty(uri.UserInfo) || !String.IsNullOrEmpty(uri.Query) || !String.IsNullOrEmpty(uri.Fragment))
            throw new Exception("API 地址需要使用 HTTPS，且不能包含账号、查询参数或片段。");
        string path = uri.AbsoluteUri.TrimEnd('/');
        return new Uri(path.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase) ? path : path + "/chat/completions");
    }
    internal static bool SameService(string first, string second)
    {
        Uri left, right;
        if (!Uri.TryCreate(first, UriKind.Absolute, out left) || !Uri.TryCreate(second, UriKind.Absolute, out right)) return false;
        return left.AbsoluteUri.TrimEnd('/') == right.AbsoluteUri.TrimEnd('/');
    }
    internal bool DeepSeek { get { return Endpoint().Host.Equals("api.deepseek.com", StringComparison.OrdinalIgnoreCase); } }
    internal void Validate()
    {
        Endpoint();
        if (String.IsNullOrWhiteSpace(Key) || Key.Any(Char.IsControl)) throw new Exception("请填写有效的 API Key。");
        if (String.IsNullOrWhiteSpace(Model) || Model.Length > 150 || Model.Any(Char.IsControl)) throw new Exception("请填写模型名称。");
        if (DeepSeek && new[] { "deepseek-chat", "deepseek-reasoner", "deepseek-v4-pro" }.Contains(Model.Trim()))
            throw new Exception("手机控制需要图片理解。DeepSeek 官方请使用 deepseek-flash。");
        if (ControlsOnly && !PreferUi) throw new Exception("仅控件模式需要开启控件读取。");
        if (MaxRequests < 1 || MaxRequests > 100) throw new Exception("每次指令的请求上限应在 1 到 100 之间。");
        if (MaxSteps < 1 || MaxSteps > 50) throw new Exception("每次指令的最大步数应在 1 到 50 之间。");
    }
    internal void Save(string path = null)
    {
        Validate();
        byte[] encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(Key.Trim()), Encoding.UTF8.GetBytes(Endpoint().AbsoluteUri), DataProtectionScope.CurrentUser);
        string contents = J.Encode(J.Obj("base_url", BaseUrl.Trim(), "model", Model.Trim(), "key_bound", Convert.ToBase64String(encrypted),
            "max_steps", MaxSteps, "max_requests", MaxRequests, "controls_only", ControlsOnly, "confirm_each", ConfirmEach, "prefer_ui", PreferUi));
        path = path ?? FilePath;
        string temp = path + ".tmp";
        File.WriteAllText(temp, contents, new UTF8Encoding(false));
        if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
    }
    internal static ApiSettings Load(string path = null)
    {
        var s = new ApiSettings();
        path = path ?? FilePath;
        if (!File.Exists(path)) return s;
        try
        {
            var d = J.Decode(File.ReadAllText(path, Encoding.UTF8));
            s.BaseUrl = J.Str(d, "base_url"); s.Model = J.Str(d, "model");
            bool bound = d.ContainsKey("key_bound");
            string protectedKey = J.Str(d, bound ? "key_bound" : "key_protected");
            byte[] entropy = bound ? Encoding.UTF8.GetBytes(s.Endpoint().AbsoluteUri) : null;
            s.Key = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protectedKey), entropy, DataProtectionScope.CurrentUser));
            object n; if (d.TryGetValue("max_steps", out n)) s.MaxSteps = Convert.ToInt32(n);
            if (d.TryGetValue("max_requests", out n)) s.MaxRequests = Convert.ToInt32(n);
            else s.MaxRequests = Math.Max(s.MaxRequests, s.MaxSteps);
            if (d.TryGetValue("controls_only", out n)) s.ControlsOnly = Convert.ToBoolean(n);
            if (d.TryGetValue("confirm_each", out n)) s.ConfirmEach = Convert.ToBoolean(n);
            if (d.TryGetValue("prefer_ui", out n)) s.PreferUi = Convert.ToBoolean(n);
            s.Validate(); return s;
        }
        catch { throw new Exception("无法读取模型配置。请在模型设置中重新保存；API Key 仅能由保存它的 Windows 用户解密。"); }
    }
}

internal sealed class ModelClient : IDisposable
{
    private readonly HttpClient client;
    private readonly ApiSettings settings;
    internal event Action RequestStarted, RequestFinished;
    internal ModelClient(ApiSettings value, HttpMessageHandler handler = null)
    {
        settings = value; settings.Validate();
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        client = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false });
        client.Timeout = TimeSpan.FromSeconds(150);
        client.MaxResponseContentBufferSize = 8 * 1024 * 1024;
    }
    internal async Task<Dictionary<string, object>> Complete(List<object> messages, CancellationToken token, bool tools)
    {
        var body = J.Obj("model", settings.Model.Trim(), "messages", messages, "stream", false, "max_tokens", 2048);
        if (settings.DeepSeek) body["thinking"] = J.Obj("type", "disabled");
        if (tools) { body["tools"] = new object[] { Agent.ToolSchema() }; body["tool_choice"] = "auto"; }
        using (var request = new HttpRequestMessage(HttpMethod.Post, settings.Endpoint()))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Key.Trim());
            request.Content = new StringContent(J.Encode(body), Encoding.UTF8, "application/json");
            token.ThrowIfCancellationRequested();
            if (RequestStarted != null) RequestStarted();
            try
            {
                using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, token).ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    if (!response.IsSuccessStatusCode) throw new Exception(ErrorForStatus((int)response.StatusCode));
                    var data = J.Decode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                    var choices = J.Array(data, "choices");
                    if (choices.Length == 0) throw new Exception("模型返回了空结果，本次没有执行操作。");
                    var choice = choices[0] as Dictionary<string, object>;
                    if (J.Str(choice, "finish_reason") == "length") throw new Exception("模型输出被截断，本次没有执行操作。请简化指令后重试。");
                    object message;
                    if (choice == null || !choice.TryGetValue("message", out message) || !(message is Dictionary<string, object>))
                        throw new Exception("模型返回格式无效，本次没有执行操作。");
                    return (Dictionary<string, object>)message;
                }
            }
            finally { if (RequestFinished != null) RequestFinished(); }
        }
    }
    internal static string ErrorForStatus(int status)
    {
        if (status == 401 || status == 403) return "模型鉴权失败（HTTP " + status + "），请检查 API Key 和模型访问权限。";
        if (status == 402) return "模型账户余额不足（HTTP 402），请检查账户额度。";
        if (status == 400 || status == 404 || status == 422) return "模型或请求不被支持（HTTP " + status + "）。请检查 API 地址，选用支持图片和工具调用的模型；DeepSeek 官方使用 deepseek-flash。";
        if (status == 429) return "模型请求过于频繁或额度受限（HTTP 429）。本次已停止，请稍后手动重试。";
        if (status >= 300 && status < 400) return "API 地址发生重定向，请直接填写最终 HTTPS 地址。为保护密钥，未跟随重定向。";
        return "模型服务暂时不可用（HTTP " + status + "）。本次已停止，请稍后手动重试。";
    }
    public void Dispose() { client.Dispose(); }
}

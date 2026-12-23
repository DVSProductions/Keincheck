using System.Globalization;

namespace Keincheck.Hub;

/// <summary>Hub 界面字符串；未登记的文案保持英文，便于逐步覆盖和回退。</summary>
internal static class HubStrings
{
    private static readonly Dictionary<string, string> s_zh = new(StringComparer.Ordinal)
    {
        ["Open hub window"] = "打开 Hub 窗口", ["Quit hub"] = "退出 Hub", ["Remote access…"] = "远程访问…",
        ["Set up AI assistant"] = "设置 AI 助手", ["Start hub at login"] = "登录时启动 Hub", ["Start hidden in tray"] = "启动时隐藏到托盘",
        ["Language"] = "语言", ["English"] = "English", ["简体中文"] = "简体中文",
        ["Kimi Code"] = "Kimi Code", ["Claude Code"] = "Claude Code", ["Claude Desktop"] = "Claude Desktop", ["All"] = "全部",
        ["Agents"] = "AI 客户端", ["connected"] = "已连接", ["No AI agent connected."] = "没有 AI 客户端连接。",
        ["Agents reach this hub through keincheck-connect. Use Set up AI assistant to add it to Claude Code, Claude Desktop or Kimi Code."] = "AI 客户端通过 keincheck-connect 连接此 Hub。使用“设置 AI 助手”将 Hub 添加到 Claude Code、Claude Desktop、Kimi Code 或 omp。",
        ["Connected agents"] = "已连接的 AI 客户端", ["No app selected"] = "未选择应用", ["Apps"] = "应用", ["No apps yet"] = "暂无应用",
        ["An app shows up here when it starts with Keincheck enabled, and stays listed so it can be launched again later."] = "应用启用 Keincheck 后会显示在此处，并保留在列表中以便稍后重新启动。",
        ["Active"] = "当前", ["Remote"] = "远程", ["Read-only"] = "只读", ["Make active"] = "设为当前", ["Release"] = "释放", ["Launch"] = "启动", ["Restart"] = "重启",
        ["This client is on another machine; the hub cannot start processes there."] = "此客户端位于另一台计算机，Hub 无法在该计算机上启动进程。",
        ["This client is on another machine; the hub cannot restart it."] = "此客户端位于另一台计算机，Hub 无法在该计算机上重启它。",
        ["Connected"] = "已连接", ["Offline"] = "离线", ["Audit log"] = "审计日志", ["AI tool calls and hub events, newest last"] = "AI 工具调用和 Hub 事件，最新记录在末尾",
        ["No tool calls yet"] = "暂无工具调用", ["Every call an agent makes, and every app that attaches or is released, is listed here as it happens."] = "AI 客户端的每次调用，以及应用的连接和释放事件，都会实时记录在此处。",
        ["Drag to resize the audit log"] = "拖动以调整审计日志大小", ["Resize the audit log"] = "调整审计日志大小",
        ["Keincheck Hub — remote access"] = "Keincheck Hub — 远程访问", ["Remote access"] = "远程访问", ["Listener state"] = "监听器状态",
        ["Enable"] = "启用", ["Disable"] = "禁用", ["Address"] = "地址", ["Port"] = "端口", ["Listener"] = "监听器", ["Credentials"] = "凭据",
        ["Machine label"] = "机器标签", ["Issue credential"] = "签发凭据", ["Revoke selected"] = "撤销所选凭据", ["No credentials issued"] = "尚未签发凭据",
        ["Issue one for each machine that should connect. Each one is listed here and can be revoked."] = "为每台需要连接的计算机签发凭据。凭据会列在此处，也可在此撤销。",
        ["Listening"] = "正在监听", ["Not running"] = "未运行", ["Off"] = "已关闭", ["Valid"] = "有效", ["Expired"] = "已过期", ["Revoked"] = "已撤销",
        ["Close"] = "关闭", ["AI client setup"] = "AI 客户端设置", ["Restart the AI client to pick up the change."] = "请重启 AI 客户端以应用更改。",
        ["Not now"] = "暂不设置", ["Let an AI assistant drive your apps?"] = "允许 AI 助手操作你的应用？", ["Set up Claude + Kimi Code"] = "设置 Claude + Kimi Code",
        ["No active client — the AI sees only the hub meta-tools."] = "没有当前应用 — AI 只能使用 Hub 管理工具。", ["AI target: {0}"] = "AI 目标：{0}",
        ["{0} connected"] = "{0} 个已连接", ["{0} offline"] = "{0} 个离线", ["{0} connected, {1} offline"] = "{0} 个已连接，{1} 个离线",
        ["{0} tool"] = "{0} 个工具", ["{0} tools"] = "{0} 个工具", ["Driven by {0}"] = "由 {0} 操作",
        ["New agents start on this app. Make active points every connected agent here."] = "新连接的 AI 客户端默认使用此应用。设为当前应用会将所有已连接客户端指向此处。",
        ["Runs on another machine. The hub cannot launch or restart it."] = "此应用运行在另一台计算机上，Hub 无法启动或重启它。",
        ["Agents can look but not change anything: every tool that would change this app is refused."] = "AI 客户端可以查看，但不能更改：所有会修改此应用的工具调用都会被拒绝。",
        ["Point every connected agent at this app."] = "将所有已连接的 AI 客户端指向此应用。",
        ["Free this app from the agent currently driving it, so another agent can take over. Use when an agent has gone away without releasing."] = "释放当前操作此应用的 AI 客户端，以便其他客户端接管。用于客户端异常退出但连接尚未断开的情况。",
        ["This client is on another machine; the hub cannot start processes there."] = "此客户端位于另一台计算机，Hub 无法在该计算机上启动进程。",
        ["This client is on another machine; the hub cannot restart it."] = "此客户端位于另一台计算机，Hub 无法在该计算机上重启它。",
        ["Issued credential"] = "已签发凭据", ["Remote access status"] = "远程访问状态", ["Issued credentials"] = "已签发凭据",
        ["Keincheck — AI client setup"] = "Keincheck — AI 客户端设置",
        ["A remote client authenticates with a certificate issued here, and verifies this hub against the same authority. Opening the listener grants nothing on its own — a client also needs a credential. Remote clients start read-only and are never selected automatically. A leaked credential can be revoked below; it stops working on the client's next connection."] = "远程客户端使用此处签发的证书进行身份验证，并通过同一证书颁发机构验证 Hub。仅开启监听器不会授予访问权限，客户端还需要凭据。远程客户端默认只读，也不会自动设为当前应用。若凭据泄露，可在下方撤销；客户端下次连接时即会失效。",
        ["Could not locate the keincheck-connect bridge. Set the KEINCHECK_CONNECT_EXE environment variable to its full path, or reinstall the hub so the bridge is co-located."] = "找不到 keincheck-connect 桥接程序。请将 KEINCHECK_CONNECT_EXE 环境变量设为其完整路径，或重新安装 Hub 以恢复桥接程序。",
        ["Let an AI assistant drive your apps?"] = "允许 AI 助手操作你的应用？", ["Set up Claude + Kimi Code"] = "设置 Claude + Kimi Code", ["Not now"] = "暂不设置",
        ["Remote access is enabled but the listener is not running."] = "远程访问已启用，但监听器未运行。", ["Remote access is OFF. No socket is open and no client can attach."] = "远程访问已关闭。没有开放端口，客户端无法连接。",
        ["Accepting remote clients on {0}."] = "正在 {0} 上接受远程客户端连接。",
        ["Issued a credential for '{0}', valid until {1}. This is a SECRET — anything holding it can attach to this hub as that machine. Set it as KEINCHECK_REMOTE on the target, or revoke it below if it leaks."] = "已为“{0}”签发凭据，有效期至 {1}。这是机密信息 — 持有它的任何人都能以该机器身份连接 Hub。请在目标机器上将其设为 KEINCHECK_REMOTE；若泄露，请在下方撤销。",
        ["{0} is already revoked or unknown."] = "{0} 已撤销或未知。", ["Revoked {0}. It stops working on that client's next connection."] = "已撤销 {0}。该凭据将在客户端下次连接时失效。",
        ["Remote access"] = "远程访问", ["Listener"] = "监听器", ["Credentials"] = "凭据",
        ["'{0}' is not a valid IP address."] = "“{0}”不是有效的 IP 地址。", ["'{0}' is not a valid port."] = "“{0}”不是有效端口。",
        ["Could not enable remote access: {0}"] = "无法启用远程访问：{0}",
        ["Address"] = "地址", ["Port"] = "端口", ["Enable"] = "启用", ["Disable"] = "禁用",
        ["127.0.0.1 is reachable only through an SSH tunnel or another forwarder. A specific interface address or 0.0.0.0 exposes the port on the network, where the client certificate is the only barrier."] = "127.0.0.1 只能通过 SSH 隧道或其他转发方式访问。指定网卡地址或 0.0.0.0 会将端口暴露到网络，此时客户端证书是唯一的访问屏障。",
        ["Becomes the '@host' in that client's id, e.g. myapp@MACHINENAME. Letters, digits, '.', '-' and '_' only."] = "将成为客户端 ID 中的“@host”，例如 myapp@MACHINENAME。仅允许字母、数字、“.”、“-”和“_”。",
        ["until {0} · via {1}{2}"] = "有效期至 {0} · 签发方式：{1}{2}", ["Serial {0}, issued {1} via {2}{3}"] = "序列号 {0}，签发于 {1}，方式：{2}{3}",
        ["Issue credential"] = "签发凭据", ["Revoke selected"] = "撤销所选凭据", ["No credentials issued"] = "尚未签发凭据",
        ["Issue one for each machine that should connect. Each one is listed here and can be revoked."] = "为每台需要连接的计算机签发凭据。凭据会列在此处，也可在此撤销。",
        ["A remote client authenticates with a certificate issued here, and verifies this hub against the same authority. Opening the listener grants nothing on its own — a client also needs a credential. Remote clients start read-only and are never selected automatically. A leaked credential can be revoked below; it stops working on the client's next connection."] = "远程客户端使用此处签发的证书进行身份验证，并通过同一证书颁发机构验证 Hub。仅开启监听器不会授予访问权限，客户端还需要凭据。远程客户端默认只读，也不会自动设为当前应用。若凭据泄露，可在下方撤销；客户端下次连接时即会失效。",
        ["an issued credential appears here"] = "签发的凭据将显示在此处", ["e.g. ci-runner"] = "例如 ci-runner",
    };

    public static string Get(string text) => CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
        ? s_zh.GetValueOrDefault(text, text) : text;

    public static string Format(string format, params object?[] args) => string.Format(CultureInfo.CurrentUICulture, Get(format), args);

    public static void Apply(string? language)
    {
        var culture = string.Equals(language, "zh-CN", StringComparison.OrdinalIgnoreCase)
            ? CultureInfo.GetCultureInfo("zh-CN")
            : CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}

# Remote Desktop Server

基于 WebSocket 的远程桌面服务端实现，支持屏幕捕获、远程控制和文件下载功能。

## 技术栈

- **框架**: .NET Framework 4.8 / WPF
- **WebSocket**: WebSocketSharp
- **屏幕捕获**: SharpDX (Direct3D11)
- **JSON处理**: Newtonsoft.Json

## 核心功能

### 1. 远程桌面控制
- 实时屏幕捕获与传输
- 鼠标操作转发（移动、点击、滚轮）
- 键盘操作转发
- 长按超时自动释放机制

### 2. 用户认证
- 基于 Token 的认证机制
- 支持文件下载权限控制

### 3. 文件管理
- 服务端文件列表查看
- 文件下载功能

### 4. 本地活动检测
- 检测服务端本地操作
- 自动阻塞远程输入防止冲突

## 项目结构

```
rpdServer/
├── WebSocketServer.cs    # WebSocket 服务管理（核心）
├── DesktopDuplicator.cs  # 屏幕捕获实现
├── InputInjector.cs      # 输入注入实现
├── RemoteSessionImage.cs # 图像数据结构
├── RemoteSessionMessage.cs # 消息数据结构
├── OperationLogger.cs    # 操作日志记录器
├── JsKeyCodeToRdpScanCodeMapping.cs # 键盘映射表
├── MainWindow.xaml(.cs)  # WPF UI
└── www/client.html       # 前端客户端
```

## 关键代码说明

### WebSocket 连接处理

```csharp
public class RemoteSessionBehavior : WebSocketBehavior
{
    protected override void OnOpen()
    {
        // 客户端连接处理
        _clientId = Context.QueryString["clientId"] ?? Guid.NewGuid().ToString();
        _session.AddClient(_clientId);
        _session.RegisterWebSocket(_clientId, this);
    }

    protected override void OnClose(CloseEventArgs e)
    {
        // 客户端断开处理
        _session.UnregisterWebSocket(_clientId, this);
        _session.RemoveClient(_clientId);
    }

    protected override void OnMessage(MessageEventArgs e)
    {
        // 消息处理（鼠标/键盘输入）
        string message = e.IsBinary ? Encoding.UTF8.GetString(e.RawData) : e.Data;
        // 解析并处理输入...
    }
}
```

### 屏幕捕获循环

```csharp
private async Task CaptureLoop(CancellationToken token)
{
    while (!token.IsCancellationRequested && _isRunning)
    {
        var bitmap = _duplicator?.CaptureFrame();
        if (bitmap != null)
        {
            var image = RemoteSessionImage.FromBitmap(bitmap, _imageIdx++, quality);
            BroadcastImage(image);
            bitmap.Dispose();
        }
        // 帧率控制...
    }
}
```

### 输入处理接口

```csharp
public void ProcessInput(string clientId, string clientIp, string data)
{
    if (_clientInputBlocked) return; // 本地活动检测

    if (data.StartsWith("key")) ProcessKey(clientIp, data);
    else if (data.StartsWith("mouse")) ProcessMouse(data);
    else if (data.StartsWith("unicode")) ProcessKeyUnicode(clientIp, data.Substring(7));
}
```

### 认证 API

```csharp
private void HandleApiLogin(HttpListenerRequest request, HttpListenerResponse response)
{
    // 解析用户名密码
    if (username == AdminUser && password == AdminPass)
    {
        string token = Guid.NewGuid().ToString("N");
        _authTokens[token] = DateTime.Now; // Token 有效期 2 小时
        // 返回成功响应...
    }
}
```

## 使用方法

### 服务端启动

```csharp
var server = new WebSocketServerManager(port: 8080);
server.LogHandler = msg => Console.WriteLine(msg);
server.Start();
```

### 客户端连接

WebSocket 端点: `ws://host:8080/rdp?clientId={clientId}`

### API 接口

| 接口 | 方法 | 说明 |
|------|------|------|
| `/api/login` | POST | 用户登录 |
| `/api/files` | GET | 获取文件列表（需认证） |
| `/api/download?file=xxx&token=xxx` | GET | 下载文件 |

## 配置项

```csharp
// WebSocketServerManager
public string FileDownloadPath { get; set; } = @"D:\IC-SCADA\logs\Operation log";

// RemoteSession
public int ImageQuality { get; set; } = 60;      // 图像质量
public int TargetFps { get; set; } = 30;         // 目标帧率
public int LongPressTimeoutSeconds { get; set; } = 20;  // 长按超时
public int LocalActivityBlockSeconds { get; set; } = 3; // 本地活动阻塞时长
```

## 安全特性

1. **Token 认证**: 所有敏感操作需要有效的认证 Token
2. **路径穿越防护**: 文件下载时校验路径合法性
3. **本地活动检测**: 防止远程与本地操作冲突
4. **输入超时保护**: 长按自动释放防止卡死

## 移植指南

### 依赖安装

```xml
<PackageReference Include="WebSocketSharp" Version="1.0.3-rc11" />
<PackageReference Include="Newtonsoft.Json" Version="13.0.3" />
<PackageReference Include="SharpDX" Version="4.2.0" />
<PackageReference Include="SharpDX.DXGI" Version="4.2.0" />
<PackageReference Include="SharpDX.Direct3D11" Version="4.2.0" />
<PackageReference Include="SharpDX.Mathematics" Version="4.2.0" />
```

### 核心模块拷贝清单

| 文件 | 用途 | 依赖 |
|------|------|------|
| WebSocketServer.cs | WebSocket 服务 | WebSocketSharp |
| DesktopDuplicator.cs | 屏幕捕获 | SharpDX |
| InputInjector.cs | 输入注入 | user32.dll |
| RemoteSessionImage.cs | 图像编码 | System.Drawing |
| RemoteSessionMessage.cs | 消息序列化 | Newtonsoft.Json |

## 注意事项

1. 需要管理员权限才能正常捕获屏幕
2. 仅支持 Windows 平台（依赖 Direct3D 和 user32）
3. 建议配合 HTTPS 使用以保证安全性
4. Token 有效期为 2 小时，超时需重新登录

## License

MIT License

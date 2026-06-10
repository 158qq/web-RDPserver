/*
    WebSocket Server for Remote Desktop
    Based on Myrtille WebSocket handling concepts
*/

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WebSocketSharp;
using WebSocketSharp.Server;

namespace rpdServer
{
    public enum RemoteSessionState
    {
        NotConnected,
        Connecting,
        Connected,
        Disconnecting,
        Disconnected
    }

    public static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        public const int VK_LBUTTON = 0x01;
        public const int VK_RBUTTON = 0x02;
        public const int VK_MBUTTON = 0x04;
    }

    public class RemoteSession
    {
        public Guid Id { get; set; }
        public RemoteSessionState State { get; set; }
        public int ClientWidth { get; set; }
        public int ClientHeight { get; set; }
        public int ImageQuality { get; set; } = 60;
        public int TargetFps { get; set; } = 30;
        
        public int LongPressTimeoutSeconds { get; set; } = 20;
        public int LocalActivityBlockSeconds { get; set; } = 3;

        public RemoteSession()
        {
            Id = Guid.NewGuid();
            State = RemoteSessionState.NotConnected;
        }
    }

    public class RemoteSessionClient
    {
        public string Id { get; set; }
        public int ImgIdx { get; set; }
        public int Latency { get; set; }
        public List<RemoteSessionBehavior> WebSockets { get; set; }

        public RemoteSessionClient(string id)
        {
            Id = id;
            WebSockets = new List<RemoteSessionBehavior>();
        }
    }

    public class RemoteDesktopSession
    {
        private DesktopDuplicator _duplicator;
        private InputInjector _inputInjector;
        private RemoteSession _session;
        private ConcurrentDictionary<string, RemoteSessionClient> _clients;
        private CancellationTokenSource _captureCts;
        private Task _captureTask;
        private int _imageIdx = 0;
        private bool _isRunning;

        private long _frameCount = 0;
        private long _lastFpsTime = 0;
        private double _currentFps = 0;
        private long _lastFrameTime = 0;
        private double _avgLatency = 0;

        // 长按超时设置
        private ConcurrentDictionary<int, Timer> _pressedKeys = new ConcurrentDictionary<int, Timer>();
        private ConcurrentDictionary<string, Timer> _pressedMouseButtons = new ConcurrentDictionary<string, Timer>();

        // 本地操作检测设置
        private DateTime _lastLocalActivityTime = DateTime.Now;
        private Timer _localActivityCheckTimer;
        private bool _clientInputBlocked = false;
        private System.Drawing.Point _lastMousePos = new System.Drawing.Point(-1, -1);

        private int LongPressTimeoutMs => _session.LongPressTimeoutSeconds * 1000;
        private int LocalActivityBlockMs => _session.LocalActivityBlockSeconds * 1000;

        public Action<string> LogHandler { get; set; }

        /// <summary>键盘操作日志记录器，由外部注入（可选）</summary>
        public OperationLogger OperationLogger { get; set; }

        public RemoteSession Session => _session;
        public bool IsRunning => _isRunning;
        public double CurrentFps => _currentFps;
        public bool IsClientInputBlocked => _clientInputBlocked;

        public RemoteDesktopSession()
        {
            _session = new RemoteSession();
            _clients = new ConcurrentDictionary<string, RemoteSessionClient>();
            _inputInjector = new InputInjector();
            StartLocalActivityMonitoring();
        }

        private void StartLocalActivityMonitoring()
        {
            _localActivityCheckTimer = new Timer(CheckLocalActivity, null, 0, 100);
        }

        private void CheckLocalActivity(object state)
        {
            bool hasActivity = false;

            // 检测鼠标位置变化
            if (NativeMethods.GetCursorPos(out var pos))
            {
                var currentPos = new System.Drawing.Point(pos.X, pos.Y);
                if (_lastMousePos.X != currentPos.X || _lastMousePos.Y != currentPos.Y)
                {
                    _lastMousePos = currentPos;
                    _lastLocalActivityTime = DateTime.Now;
                    hasActivity = true;
                }
            }

            // 检测鼠标按键
            if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_LBUTTON) & 0x8000) != 0 ||
                (NativeMethods.GetAsyncKeyState(NativeMethods.VK_RBUTTON) & 0x8000) != 0 ||
                (NativeMethods.GetAsyncKeyState(NativeMethods.VK_MBUTTON) & 0x8000) != 0)
            {
                _lastLocalActivityTime = DateTime.Now;
                hasActivity = true;
            }

            // 检测键盘按键
            for (int i = 8; i <= 255; i++)
            {
                if ((NativeMethods.GetAsyncKeyState(i) & 0x8000) != 0)
                {
                    _lastLocalActivityTime = DateTime.Now;
                    hasActivity = true;
                    break;
                }
            }

            // 更新客户端输入阻塞状态
            UpdateClientInputBlockedState(hasActivity);
        }

        private void UpdateClientInputBlockedState(bool hasLocalActivity)
        {
            if (hasLocalActivity)
            {
                if (!_clientInputBlocked)
                {
                    _clientInputBlocked = true;
                    Log("检测到本地操作，暂时禁止客户端输入");
                    BroadcastLocalActivityStatus(true);
                }
            }
            else
            {
                var timeSinceLastActivity = DateTime.Now - _lastLocalActivityTime;
                if (_clientInputBlocked && timeSinceLastActivity.TotalMilliseconds >= LocalActivityBlockMs)
                {
                    _clientInputBlocked = false;
                    Log($"本地操作已停止{_session.LocalActivityBlockSeconds}秒，允许客户端输入");
                    BroadcastLocalActivityStatus(false);
                }
            }
        }

        private void BroadcastLocalActivityStatus(bool isActive)
        {
            foreach (var client in _clients.Values)
            {
                lock (client.WebSockets)
                {
                    foreach (var ws in client.WebSockets.ToArray())
                    {
                        try
                        {
                            var msg = new RemoteSessionMessage { Type = MessageType.LocalActivity, Text = isActive.ToString() };
                            ws.SendMessage(msg);
                        }
                        catch
                        {
                        }
                    }
                }
            }
        }

        public void Start(int width = 1920, int height = 1080)
        {
            if (_isRunning) return;

            _session.ClientWidth = width;
            _session.ClientHeight = height;

            _session.State = RemoteSessionState.Connected;
            _isRunning = true;

            Log($"远程会话已启动");
        }

        private void StartCapture()
        {
            if (_duplicator != null || _captureTask != null) return;

            _duplicator = new DesktopDuplicator();
            _duplicator.Initialize();

            var captureMode = _duplicator.UsingFallback ? "GDI+ BitBlt" : "DXGI";
            Log($"开始屏幕捕获: {captureMode} {_duplicator.Width} x {_duplicator.Height}");

            _captureCts = new CancellationTokenSource();
            _captureTask = Task.Run(() => CaptureLoop(_captureCts.Token));
        }

        private void StopCapture()
        {
            _captureCts?.Cancel();
            _captureTask?.Wait(1000);
            _captureTask = null;
            _captureCts = null;

            _duplicator?.Dispose();
            _duplicator = null;

            Log("屏幕捕获已停止");
        }

        public void Stop()
        {
            if (!_isRunning) return;

            _isRunning = false;
            _session.State = RemoteSessionState.Disconnected;

            StopCapture();

            Log($"远程会话已停止: {_session.Id}");
        }

        private async Task CaptureLoop(CancellationToken token)
        {
            _lastFpsTime = DateTime.Now.Ticks;
            _lastFrameTime = DateTime.Now.Ticks;

            while (!token.IsCancellationRequested && _isRunning)
            {
                var frameStart = DateTime.Now;

                try
                {
                    var captureStart = DateTime.Now;
                    var bitmap = _duplicator?.CaptureFrame();
                    var captureTime = DateTime.Now - captureStart;

                    if (bitmap != null)
                    {
                        var encodeStart = DateTime.Now;
                    var image = RemoteSessionImage.FromBitmap(
                        bitmap,
                        _imageIdx++,
                        _session.ImageQuality);
                    var encodeTime = DateTime.Now - encodeStart;

                        var sendStart = DateTime.Now;
                        BroadcastImage(image);
                        var sendTime = DateTime.Now - sendStart;

                        bitmap.Dispose();
                        UpdateFps();
                    }

                    var elapsed = DateTime.Now - frameStart;
                    var frameInterval = TimeSpan.FromMilliseconds(1000.0 / _session.TargetFps);
                    var delay = frameInterval - elapsed;
                    if (delay > TimeSpan.Zero)
                    {
                        await Task.Delay(delay, token);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Log($"Capture error: {ex.Message}");
                }
            }
        }

        private void Log(string message)
        {
            LogHandler?.Invoke(message);
            Console.WriteLine(message);
        }

        private void UpdateFps()
        {
            _frameCount++;
            long currentTime = DateTime.Now.Ticks;
            long elapsedTicks = currentTime - _lastFpsTime;

            if (elapsedTicks >= TimeSpan.TicksPerSecond)
            {
                _currentFps = _frameCount * TimeSpan.TicksPerSecond / (double)elapsedTicks;
                _frameCount = 0;
                _lastFpsTime = currentTime;

                long frameInterval = currentTime - _lastFrameTime;
                _avgLatency = frameInterval / (double)TimeSpan.TicksPerMillisecond;
                _lastFrameTime = currentTime;
            }
        }

        public void AddClient(string clientId)
        {
            var client = new RemoteSessionClient(clientId);
            _clients.TryAdd(clientId, client);
            Log($"客户端已连接");

            if (_clients.Count == 1)
            {
                StartCapture();
            }
        }

        public void RemoveClient(string clientId)
        {
            if (_clients.TryRemove(clientId, out var client))
            {
                Log($"客户端已断开");

                if (_clients.Count == 0)
                {
                    StopCapture();
                }
            }
        }

        public void RegisterWebSocket(string clientId, RemoteSessionBehavior behavior)
        {
            if (_clients.TryGetValue(clientId, out var client))
            {
                lock (client.WebSockets)
                {
                    if (!client.WebSockets.Contains(behavior))
                    {
                        client.WebSockets.Add(behavior);
                    }
                }
            }
        }

        public void UnregisterWebSocket(string clientId, RemoteSessionBehavior behavior)
        {
            if (_clients.TryGetValue(clientId, out var client))
            {
                lock (client.WebSockets)
                {
                    client.WebSockets.Remove(behavior);
                }
            }
        }

        public void BroadcastImage(RemoteSessionImage image)
        {
            foreach (var client in _clients.Values)
            {
                lock (client.WebSockets)
                {
                    foreach (var ws in client.WebSockets.ToArray())
                    {
                        try
                        {
                            ws.SendImage(image);
                        }
                        catch
                        {
                        }
                    }
                }
            }
        }

        public void ProcessInput(string clientId, string clientIp, string data)
        {
            if (_clientInputBlocked) return;

            if (data.StartsWith("key"))
            {
                ProcessKey(clientIp, data);
            }
            else if (data.StartsWith("mouse"))
            {
                ProcessMouse(data);
            }
            else if (data.StartsWith("unicode"))
            {
                ProcessKeyUnicode(clientIp, data.Substring(7));
            }
        }

        private void ProcessKey(string clientIp, string data)
        {
            try
            {
                var parts = data.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 4)
                {
                    var keyCode = int.Parse(parts[1]);
                    var scanCode = int.Parse(parts[2]);
                    var isExtended = bool.Parse(parts[3]);
                    var isPressed = parts.Length > 4 ? bool.Parse(parts[4]) : true;

                    if (isPressed)
                    {
                        // 按键按下，启动超时计时器
                        var inputStr = $"{scanCode}-1-{(isExtended ? "1" : "0")}";
                        _inputInjector.ProcessKeyboardInput(inputStr);

                        // 记录键盘操作日志
                        OperationLogger?.LogKeyDown(clientIp, keyCode, scanCode, isExtended);

                        // 设置长按超时，20秒后自动弹起
                        _pressedKeys.AddOrUpdate(keyCode,
                            (k) => new Timer((state) => AutoReleaseKey(k, scanCode, isExtended), null, LongPressTimeoutMs, Timeout.Infinite),
                            (k, existingTimer) =>
                            {
                                existingTimer.Change(LongPressTimeoutMs, Timeout.Infinite);
                                return existingTimer;
                            });
                    }
                    else
                    {
                        // 按键释放，取消超时计时器
                        var inputStr = $"{scanCode}-0-{(isExtended ? "1" : "0")}";
                        _inputInjector.ProcessKeyboardInput(inputStr);

                        // 记录键盘操作日志
                        OperationLogger?.LogKeyUp(clientIp, keyCode, scanCode, isExtended);

                        if (_pressedKeys.TryRemove(keyCode, out var timer))
                        {
                            timer.Dispose();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ProcessKey error: {ex.Message}");
            }
        }

        private void AutoReleaseKey(int keyCode, int scanCode, bool isExtended)
        {
            try
            {
                if (_pressedKeys.TryRemove(keyCode, out var timer))
                {
                    timer.Dispose();
                    var inputStr = $"{scanCode}-0-{(isExtended ? "1" : "0")}";
                    _inputInjector.ProcessKeyboardInput(inputStr);
                    Log($"按键 {keyCode} 长按超时自动弹起");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"AutoReleaseKey error: {ex.Message}");
            }
        }

        private void ProcessMouse(string data)
        {
            try
            {
                var parts = data.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 4)
                {
                    var x = int.Parse(parts[1]);
                    var y = int.Parse(parts[2]);
                    var action = parts[3];

                    if (action == "move")
                    {
                        _inputInjector.ProcessMouseMove($"{x}-{y}");
                    }
                    else if (action == "leftdown")
                    {
                        _inputInjector.ProcessMouseButton("left", $"1-{x}-{y}");
                        StartMouseButtonTimeout("left", x, y);
                    }
                    else if (action == "leftup")
                    {
                        _inputInjector.ProcessMouseButton("left", $"0-{x}-{y}");
                        CancelMouseButtonTimeout("left");
                    }
                    else if (action == "rightdown")
                    {
                        _inputInjector.ProcessMouseButton("right", $"1-{x}-{y}");
                        StartMouseButtonTimeout("right", x, y);
                    }
                    else if (action == "rightup")
                    {
                        _inputInjector.ProcessMouseButton("right", $"0-{x}-{y}");
                        CancelMouseButtonTimeout("right");
                    }
                    else if (action == "middledown")
                    {
                        _inputInjector.ProcessMouseButton("middle", $"1-{x}-{y}");
                        StartMouseButtonTimeout("middle", x, y);
                    }
                    else if (action == "middleup")
                    {
                        _inputInjector.ProcessMouseButton("middle", $"0-{x}-{y}");
                        CancelMouseButtonTimeout("middle");
                    }
                    else if (action == "wheelup")
                    {
                        _inputInjector.ProcessMouseWheel("up", $"{x}-{y}");
                    }
                    else if (action == "wheeldown")
                    {
                        _inputInjector.ProcessMouseWheel("down", $"{x}-{y}");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ProcessMouse error: {ex.Message}");
            }
        }

        private void StartMouseButtonTimeout(string button, int x, int y)
        {
            _pressedMouseButtons.AddOrUpdate(button,
                (btn) => new Timer((state) => AutoReleaseMouseButton(btn, x, y), null, LongPressTimeoutMs, Timeout.Infinite),
                (btn, existingTimer) =>
                {
                    existingTimer.Change(LongPressTimeoutMs, Timeout.Infinite);
                    return existingTimer;
                });
        }

        private void CancelMouseButtonTimeout(string button)
        {
            if (_pressedMouseButtons.TryRemove(button, out var timer))
            {
                timer.Dispose();
            }
        }

        private void AutoReleaseMouseButton(string button, int x, int y)
        {
            try
            {
                if (_pressedMouseButtons.TryRemove(button, out var timer))
                {
                    timer.Dispose();
                    _inputInjector.ProcessMouseButton(button, $"0-{x}-{y}");
                    Log($"鼠标{button}键长按超时自动弹起");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"AutoReleaseMouseButton error: {ex.Message}");
            }
        }

        private void ProcessKeyUnicode(string clientIp, string args)
        {
            _inputInjector.ProcessUnicodeInput(args);
            // Unicode 输入也记录日志
            if (int.TryParse(args.Split('|')[0], out int charCode))
                OperationLogger?.LogUnicode(clientIp, charCode, true);
        }
    }

    public class RemoteSessionBehavior : WebSocketBehavior
    {
        private string _clientId;
        private RemoteDesktopSession _session;
        private bool _binary;

        public RemoteSessionBehavior(RemoteDesktopSession session, bool binary = true)
        {
            _session = session;
            _binary = binary;
        }

        protected override void OnOpen()
        {
            _clientId = Context.QueryString["clientId"] ?? Guid.NewGuid().ToString();
            _session.AddClient(_clientId);
            _session.RegisterWebSocket(_clientId, this);

            var msg = new RemoteSessionMessage { Type = MessageType.Connected };
            SendMessage(msg);

            var localActivityMsg = new RemoteSessionMessage { Type = MessageType.LocalActivity, Text = _session.IsClientInputBlocked.ToString() };
            SendMessage(localActivityMsg);

            Console.WriteLine($"WebSocket opened: {_clientId}");
        }

        protected override void OnClose(CloseEventArgs e)
        {
            _session.UnregisterWebSocket(_clientId, this);
            _session.RemoveClient(_clientId);
            Console.WriteLine($"WebSocket closed: {_clientId}");
        }

        protected override void OnError(ErrorEventArgs e)
        {
            Console.WriteLine($"WebSocket error: {e.Message}");
        }

        protected override void OnMessage(MessageEventArgs e)
        {
            try
            {
                string message = e.IsBinary ? Encoding.UTF8.GetString(e.RawData) : e.Data;

                var parts = message.Split(new[] { "&" }, StringSplitOptions.None);
                if (parts.Length >= 2)
                {
                    var clientId = parts[0];
                    var data = Uri.UnescapeDataString(parts[1]);
                    var clientIp = Context.UserEndPoint?.Address?.ToString() ?? "unknown";

                    _session.ProcessInput(clientId, clientIp, data);

                    if (parts.Length >= 5)
                    {
                        var timestamp = long.Parse(parts[4]);
                        var ack = new RemoteSessionMessage { Type = MessageType.Ack, Text = timestamp.ToString() };
                        SendMessage(ack);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"OnMessage error: {ex.Message}");
            }
        }

        public void SendImage(RemoteSessionImage image)
        {
            if (_binary)
            {
                Send(image.ToBinary());
            }
            else
            {
                Send(image.ToText());
            }
        }

        public void SendMessage(RemoteSessionMessage message)
        {
            if (_binary)
            {
                Send(Encoding.UTF8.GetBytes(message.ToJson()));
            }
            else
            {
                Send(message.ToJson());
            }
        }
    }

    public class WebSocketServerManager : IDisposable
    {
        private WebSocketServer _server;
        private RemoteDesktopSession _session;
        private int _port;
        private int _httpPort;
        private System.Net.HttpListener _httpListener;

        // 登录认证
        private ConcurrentDictionary<string, DateTime> _authTokens = new ConcurrentDictionary<string, DateTime>();
        private const string AdminUser = "admin";
        private const string AdminPass = "admin9527";
        private static readonly TimeSpan TokenExpiry = TimeSpan.FromHours(2);

        /// <summary>文件下载根目录</summary>
        public string FileDownloadPath { get; set; } = @"D:\IC-SCADA\logs\Operation log";

        public RemoteDesktopSession Session => _session;
        public int Port => _port;
        public bool IsRunning => _server?.IsListening ?? false;
        public Action<string> LogHandler { get; set; }

        /// <summary>键盘操作日志记录器，设置后自动注入到 Session</summary>
        public OperationLogger OperationLogger { get; set; }

        public WebSocketServerManager(int port = 8080)
        {
            _port = port;
            _httpPort = port + 1;
            _session = new RemoteDesktopSession();
        }

        public void Start()
        {
            _server = new WebSocketServer(System.Net.IPAddress.Any, _port, false);
            _server.AddWebSocketService("/rdp", () => new RemoteSessionBehavior(_session, true));
            _server.Start();

            _session.LogHandler = LogHandler;
            _session.OperationLogger = OperationLogger;
            _session.Start();

            StartHttpServer();
        }

        private void StartHttpServer()
        {
            try
            {
                _httpListener = new System.Net.HttpListener();
                _httpListener.Prefixes.Add($"http://localhost:{_httpPort}/");
                _httpListener.Prefixes.Add($"http://127.0.0.1:{_httpPort}/");
                _httpListener.Prefixes.Add($"http://*:{_httpPort}/");

                _httpListener.Start();

                Task.Run(() => HttpListenerLoop());
            }
            catch (System.Net.HttpListenerException ex)
            {
                Log($"HTTP server start failed: {ex.Message}");
            }
            catch (Exception ex)
            {
                Log($"HTTP server start failed: {ex.Message}");
            }
        }

        private async Task HttpListenerLoop()
        {
            try
            {
                while (_httpListener != null && _httpListener.IsListening)
                {
                    var context = await _httpListener.GetContextAsync();
                    HandleHttpContext(context);
                }
            }
            catch (Exception ex)
            {
                if (_httpListener != null && _httpListener.IsListening)
                {
                    Log($"HTTP listener error: {ex.Message}");
                }
            }
        }

        private void HandleHttpContext(System.Net.HttpListenerContext context)
        {
            var request = context.Request;
            var response = context.Response;

            try
            {
                string localPath = request.Url.LocalPath;
                string method = request.HttpMethod;

                // API 路由
                if (localPath == "/api/login" && method == "POST")
                {
                    HandleApiLogin(request, response);
                    return;
                }
                if (localPath == "/api/files" && method == "GET")
                {
                    HandleApiFiles(request, response);
                    return;
                }
                if (localPath == "/api/download" && method == "GET")
                {
                    HandleApiDownload(request, response);
                    return;
                }

                // 静态文件
                if (localPath == "/" || localPath == "/index.html")
                {
                    localPath = "/client.html";
                }

                string filePath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "www", localPath.TrimStart('/'));

                if (System.IO.File.Exists(filePath))
                {
                    byte[] buffer = System.IO.File.ReadAllBytes(filePath);
                    AddCorsHeaders(response);
                    response.ContentLength64 = buffer.Length;
                    response.ContentType = GetContentType(filePath);
                    response.OutputStream.Write(buffer, 0, buffer.Length);
                }
                else
                {
                    response.StatusCode = 404;
                    byte[] buffer = System.Text.Encoding.UTF8.GetBytes("404 Not Found");
                    response.ContentLength64 = buffer.Length;
                    response.OutputStream.Write(buffer, 0, buffer.Length);
                }
            }
            catch (Exception ex)
            {
                response.StatusCode = 500;
                byte[] buffer = System.Text.Encoding.UTF8.GetBytes("Internal Server Error: " + ex.Message);
                response.ContentLength64 = buffer.Length;
                response.OutputStream.Write(buffer, 0, buffer.Length);
            }
            finally
            {
                response.Close();
            }
        }

        private void AddCorsHeaders(System.Net.HttpListenerResponse response)
        {
            response.AddHeader("Access-Control-Allow-Origin", "*");
            response.AddHeader("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
            response.AddHeader("Access-Control-Allow-Headers", "Content-Type, Authorization");
        }

        private void HandleApiLogin(System.Net.HttpListenerRequest request, System.Net.HttpListenerResponse response)
        {
            try
            {
                string body;
                using (var reader = new System.IO.StreamReader(request.InputStream, request.ContentEncoding))
                {
                    body = reader.ReadToEnd();
                }

                // 简单 JSON 解析
                string username = null;
                string password = null;
                if (body.Contains("\"username\""))
                {
                    int uStart = body.IndexOf("\"username\"") + 11;
                    uStart = body.IndexOf('"', uStart) + 1;
                    int uEnd = body.IndexOf('"', uStart);
                    username = body.Substring(uStart, uEnd - uStart);
                }
                if (body.Contains("\"password\""))
                {
                    int pStart = body.IndexOf("\"password\"") + 11;
                    pStart = body.IndexOf('"', pStart) + 1;
                    int pEnd = body.IndexOf('"', pStart);
                    password = body.Substring(pStart, pEnd - pStart);
                }

                string json;
                if (username == AdminUser && password == AdminPass)
                {
                    string token = Guid.NewGuid().ToString("N");
                    _authTokens[token] = DateTime.Now;
                    json = $"{{\"success\":true,\"token\":\"{token}\"}}";
                    Log($"用户 {username} 登录成功");
                }
                else
                {
                    json = "{\"success\":false,\"message\":\"用户名或密码错误\"}";
                    response.StatusCode = 401;
                }

                AddCorsHeaders(response);
                byte[] buffer = System.Text.Encoding.UTF8.GetBytes(json);
                response.ContentLength64 = buffer.Length;
                response.ContentType = "application/json";
                response.OutputStream.Write(buffer, 0, buffer.Length);
            }
            catch (Exception ex)
            {
                response.StatusCode = 500;
                byte[] buffer = System.Text.Encoding.UTF8.GetBytes($"{{\"success\":false,\"message\":\"{ex.Message}\"}}");
                response.ContentLength64 = buffer.Length;
                response.ContentType = "application/json";
                response.OutputStream.Write(buffer, 0, buffer.Length);
            }
        }

        private string ValidateToken(System.Net.HttpListenerRequest request)
        {
            string authHeader = request.Headers["Authorization"];
            if (string.IsNullOrEmpty(authHeader)) return null;

            string token = authHeader.StartsWith("Bearer ") ? authHeader.Substring(7) : authHeader;

            if (_authTokens.TryGetValue(token, out var created))
            {
                if (DateTime.Now - created < TokenExpiry)
                {
                    return token;
                }
                else
                {
                    _authTokens.TryRemove(token, out _);
                }
            }
            return null;
        }

        private void HandleApiFiles(System.Net.HttpListenerRequest request, System.Net.HttpListenerResponse response)
        {
            string token = ValidateToken(request);
            if (token == null)
            {
                response.StatusCode = 401;
                byte[] buf = System.Text.Encoding.UTF8.GetBytes("{\"success\":false,\"message\":\"未登录或登录已过期\"}");
                AddCorsHeaders(response);
                response.ContentLength64 = buf.Length;
                response.ContentType = "application/json";
                response.OutputStream.Write(buf, 0, buf.Length);
                return;
            }

            try
            {
                string basePath = FileDownloadPath;
                if (!System.IO.Directory.Exists(basePath))
                {
                    basePath = @"D:\IC-SCADA\logs\Operation log";
                }

                var files = System.IO.Directory.GetFiles(basePath);
                var dirs = System.IO.Directory.GetDirectories(basePath);

                var sb = new StringBuilder();
                sb.Append("{\"success\":true,\"path\":\"");
                sb.Append(EscapeJson(basePath));
                sb.Append("\",\"items\":[");

                bool first = true;
                foreach (var dir in dirs)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    var di = new System.IO.DirectoryInfo(dir);
                    sb.Append("{\"name\":\"");
                    sb.Append(EscapeJson(di.Name));
                    sb.Append("\",\"type\":\"dir\",\"size\":0,\"date\":\"");
                    sb.Append(di.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"));
                    sb.Append("\"}");
                }
                foreach (var file in files)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    var fi = new System.IO.FileInfo(file);
                    sb.Append("{\"name\":\"");
                    sb.Append(EscapeJson(fi.Name));
                    sb.Append("\",\"type\":\"file\",\"size\":");
                    sb.Append(fi.Length);
                    sb.Append(",\"date\":\"");
                    sb.Append(fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"));
                    sb.Append("\"}");
                }

                sb.Append("]}");

                AddCorsHeaders(response);
                byte[] buffer = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
                response.ContentLength64 = buffer.Length;
                response.ContentType = "application/json";
                response.OutputStream.Write(buffer, 0, buffer.Length);
            }
            catch (Exception ex)
            {
                response.StatusCode = 500;
                byte[] buf = System.Text.Encoding.UTF8.GetBytes($"{{\"success\":false,\"message\":\"{EscapeJson(ex.Message)}\"}}");
                AddCorsHeaders(response);
                response.ContentLength64 = buf.Length;
                response.ContentType = "application/json";
                response.OutputStream.Write(buf, 0, buf.Length);
            }
        }

        private void HandleApiDownload(System.Net.HttpListenerRequest request, System.Net.HttpListenerResponse response)
        {
            // 优先从URL参数取token（浏览器<a>标签下载无法设置Header），再fallback到Authorization header
            string urlToken = request.QueryString["token"];
            string token = null;
            if (!string.IsNullOrEmpty(urlToken))
            {
                if (_authTokens.TryGetValue(urlToken, out var created) && DateTime.Now - created < TokenExpiry)
                    token = urlToken;
            }
            if (token == null)
                token = ValidateToken(request);

            if (token == null)
            {
                response.StatusCode = 401;
                byte[] buf = System.Text.Encoding.UTF8.GetBytes("{\"success\":false,\"message\":\"未登录或登录已过期\"}");
                AddCorsHeaders(response);
                response.ContentLength64 = buf.Length;
                response.ContentType = "application/json";
                response.OutputStream.Write(buf, 0, buf.Length);
                return;
            }

            try
            {
                string fileName = request.QueryString["file"];
                if (string.IsNullOrEmpty(fileName))
                {
                    response.StatusCode = 400;
                    byte[] buf = System.Text.Encoding.UTF8.GetBytes("{\"success\":false,\"message\":\"缺少文件名\"}");
                    AddCorsHeaders(response);
                    response.ContentLength64 = buf.Length;
                    response.ContentType = "application/json";
                    response.OutputStream.Write(buf, 0, buf.Length);
                    return;
                }

                string filePath = System.IO.Path.Combine(FileDownloadPath, fileName);

                // 安全检查：防止路径穿越
                string fullBase = System.IO.Path.GetFullPath(FileDownloadPath);
                string fullFile = System.IO.Path.GetFullPath(filePath);
                if (!fullFile.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
                {
                    response.StatusCode = 403;
                    byte[] buf = System.Text.Encoding.UTF8.GetBytes("{\"success\":false,\"message\":\"禁止访问\"}");
                    AddCorsHeaders(response);
                    response.ContentLength64 = buf.Length;
                    response.ContentType = "application/json";
                    response.OutputStream.Write(buf, 0, buf.Length);
                    return;
                }

                if (!System.IO.File.Exists(filePath))
                {
                    response.StatusCode = 404;
                    byte[] buf = System.Text.Encoding.UTF8.GetBytes("{\"success\":false,\"message\":\"文件不存在\"}");
                    AddCorsHeaders(response);
                    response.ContentLength64 = buf.Length;
                    response.ContentType = "application/json";
                    response.OutputStream.Write(buf, 0, buf.Length);
                    return;
                }

                var fi = new System.IO.FileInfo(filePath);
                AddCorsHeaders(response);
                response.AddHeader("Content-Disposition", $"attachment; filename=\"{Uri.EscapeDataString(fileName)}\"");
                response.ContentLength64 = fi.Length;
                response.ContentType = "application/octet-stream";

                using (var fs = System.IO.File.OpenRead(filePath))
                {
                    fs.CopyTo(response.OutputStream);
                }
            }
            catch (Exception ex)
            {
                response.StatusCode = 500;
                byte[] buf = System.Text.Encoding.UTF8.GetBytes($"{{\"success\":false,\"message\":\"{EscapeJson(ex.Message)}\"}}");
                AddCorsHeaders(response);
                response.ContentLength64 = buf.Length;
                response.ContentType = "application/json";
                response.OutputStream.Write(buf, 0, buf.Length);
            }
        }

        private string EscapeJson(string text)
        {
            return text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
        }

        private string GetContentType(string filePath)
        {
            string extension = System.IO.Path.GetExtension(filePath).ToLower();
            switch (extension)
            {
                case ".html": return "text/html";
                case ".js": return "text/javascript";
                case ".css": return "text/css";
                case ".png": return "image/png";
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                default: return "application/octet-stream";
            }
        }

        private void Log(string message)
        {
            LogHandler?.Invoke(message);
            Console.WriteLine(message);
        }

        public void Stop()
        {
            _httpListener?.Stop();
            _httpListener?.Close();
            _httpListener = null;

            _session.Stop();
            _server?.Stop();
            Log("Server stopped");
        }

        public void Dispose()
        {
            Stop();
            _server = null;
        }
    }
}
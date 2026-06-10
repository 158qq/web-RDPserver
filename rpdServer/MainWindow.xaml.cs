using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;

namespace rpdServer
{
    public partial class MainWindow : Window
    {
        private WebSocketServerManager _wsServer;
        private OperationLogger _opLogger;
        private string _settingFile;

        public MainWindow()
        {
            InitializeComponent();
            _settingFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.ini");
            LoadSettings();
        }

        private void LoadSettings()
        {
            try
            {
                if (File.Exists(_settingFile))
                {
                    foreach (var line in File.ReadAllLines(_settingFile))
                    {
                        var parts = line.Split(new[] { '=' }, 2);
                        if (parts.Length == 2)
                        {
                            var key = parts[0].Trim();
                            var val = parts[1].Trim();
                            switch (key)
                            {
                                case "LogPath": txtLogPath.Text = val; break;
                                case "Port": txtPort.Text = val; break;
                                case "Fps": txtTargetFps.Text = val; break;
                                case "Quality": txtQuality.Text = val; break;
                                case "LongPressTimeout": txtLongPressTimeout.Text = val; break;
                                case "LocalActivityBlock": txtLocalActivityBlock.Text = val; break;
                            }
                        }
                    }
                }
            }
            catch { /* ignore */ }
        }

        private void SaveSettings()
        {
            try
            {
                var lines = new[]
                {
                    $"LogPath={txtLogPath.Text}",
                    $"Port={txtPort.Text}",
                    $"Fps={txtTargetFps.Text}",
                    $"Quality={txtQuality.Text}",
                    $"LongPressTimeout={txtLongPressTimeout.Text}",
                    $"LocalActivityBlock={txtLocalActivityBlock.Text}",
                };
                File.WriteAllLines(_settingFile, lines);
            }
            catch { /* ignore */ }
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            AutoStartServer();
        }

        private string GetLocalIPAddress()
        {
            try
            {
                var host = Dns.GetHostEntry(Dns.GetHostName());
                foreach (var ip in host.AddressList)
                {
                    if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                    {
                        return ip.ToString();
                    }
                }
                return "localhost";
            }
            catch
            {
                return "localhost";
            }
        }

        private void CreateOperationLogger()
        {
            _opLogger?.Dispose();
            string logPath = txtLogPath.Text?.Trim();
            if (string.IsNullOrEmpty(logPath))
                logPath = @"D:\IC-SCADA\logs\Operation log";

            _opLogger = new OperationLogger(logPath);
            Log($"键盘操作日志路径: {logPath}");
        }

        private void AutoStartServer()
        {
            try
            {
                int port = int.TryParse(txtPort.Text, out int p) ? p : 8080;
                string localIP = GetLocalIPAddress();
                _wsServer = new WebSocketServerManager(port);
                _wsServer.LogHandler = Log;
                CreateOperationLogger();
                _wsServer.OperationLogger = _opLogger;
                _wsServer.FileDownloadPath = txtLogPath.Text?.Trim() ?? @"D:\IC-SCADA\logs\Operation log";
                _wsServer.Start();

                btnStartServer.Content = "停止服务器";
                Log($"访问地址: http://{localIP}:{port + 1}/");
            }
            catch (Exception ex)
            {
                Log($"服务器启动失败: {ex.Message}");
                MessageBox.Show($"服务器启动失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Log(string message)
        {
            Dispatcher.Invoke(() =>
            {
                txtLog.AppendText($"{DateTime.Now:HH:mm:ss} - {message}\n");
                txtLog.ScrollToEnd();
            });
        }

        private void BtnStartServer_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_wsServer == null)
                {
                    int port = int.TryParse(txtPort.Text, out int p) ? p : 8080;
                    string localIP = GetLocalIPAddress();
                    _wsServer = new WebSocketServerManager(port);
                    _wsServer.LogHandler = Log;
                    CreateOperationLogger();
                    _wsServer.OperationLogger = _opLogger;
                    ApplySettings();
                    _wsServer.FileDownloadPath = txtLogPath.Text?.Trim() ?? @"D:\IC-SCADA\logs\Operation log";
                    _wsServer.Start();

                    btnStartServer.Content = "停止服务器";
                    Log($"WebSocket 服务器已启动: ws://localhost:{port}/rdp");
                    Log($"访问地址: http://{localIP}:{port + 1}/");
                }
                else
                {
                    _wsServer.Stop();
                    _wsServer.Dispose();
                    _wsServer = null;

                    btnStartServer.Content = "启动服务器";
                    Log("WebSocket 服务器已停止");
                }
            }
            catch (Exception ex)
            {
                Log($"服务器错误: {ex.Message}");
                MessageBox.Show($"服务器错误: {ex.Message}\n\n{ex.StackTrace}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnApplySettings_Click(object sender, RoutedEventArgs e)
        {
            if (_wsServer != null && _wsServer.IsRunning)
            {
                ApplySettings();
                SaveSettings();

                // 路径变更时重建日志记录器
                CreateOperationLogger();
                _wsServer.OperationLogger = _opLogger;
                _wsServer.FileDownloadPath = txtLogPath.Text?.Trim() ?? @"D:\IC-SCADA\logs\Operation log";

                Log("设置已更新");
            }
            else
            {
                Log("请先启动服务器");
            }
        }

        private void ApplySettings()
        {
            if (_wsServer == null || _wsServer.Session == null || _wsServer.Session.Session == null) return;

            int fps = int.TryParse(txtTargetFps.Text, out int f) ? f : 30;
            int quality = int.TryParse(txtQuality.Text, out int q) ? q : 60;
            int longPressTimeout = int.TryParse(txtLongPressTimeout.Text, out int lpt) ? lpt : 20;
            int localActivityBlock = int.TryParse(txtLocalActivityBlock.Text, out int lab) ? lab : 3;

            var session = _wsServer.Session.Session;
            session.TargetFps = Clamp(fps, 1, 60);
            session.ImageQuality = Clamp(quality, 10, 100);
            session.LongPressTimeoutSeconds = Clamp(longPressTimeout, 5, 120);
            session.LocalActivityBlockSeconds = Clamp(localActivityBlock, 1, 30);
        }

        private int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private void BtnBrowseLogPath_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "选择键盘操作日志保存目录";
                dialog.ShowNewFolderButton = true;

                // 设置默认路径
                string currentPath = txtLogPath.Text?.Trim();
                if (!string.IsNullOrEmpty(currentPath) && Directory.Exists(currentPath))
                {
                    dialog.SelectedPath = currentPath;
                }
                else
                {
                    dialog.SelectedPath = @"D:\IC-SCADA\logs\Operation log";
                }

                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    txtLogPath.Text = dialog.SelectedPath;
                    Log($"日志路径已变更: {dialog.SelectedPath}");

                    // 如果服务器正在运行，即时切换
                    if (_wsServer != null && _wsServer.IsRunning)
                    {
                        CreateOperationLogger();
                        _wsServer.OperationLogger = _opLogger;
                    }
                }
            }
        }


        private void BtnOpenClient_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string clientPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "www", "client.html");
                if (File.Exists(clientPath))
                {
                    System.Diagnostics.Process.Start(clientPath);
                    Log("客户端浏览器已打开");
                }
                else
                {
                    MessageBox.Show($"客户端文件不存在: {clientPath}", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                Log($"打开客户端失败: {ex.Message}");
                MessageBox.Show($"打开客户端失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            SaveSettings();
            _opLogger?.Dispose();
            _wsServer?.Stop();
            _wsServer?.Dispose();
            base.OnClosed(e);
        }
    }
}

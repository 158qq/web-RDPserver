/*
    OperationLogger - 按客户端IP记录键盘操作日志
    每个IP对应一个独立的 .log 文件，存于指定目录
*/

using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace rpdServer
{
    /// <summary>
    /// 按客户端 IP 记录操作日志，每个 IP 对应独立的 .log 文件。
    /// 线程安全：使用 ConcurrentDictionary + StreamWriter 锁。
    /// </summary>
    public class OperationLogger : IDisposable
    {
        private readonly ConcurrentDictionary<string, StreamWriter> _writers
            = new ConcurrentDictionary<string, StreamWriter>();

        private string _logDirectory;
        private bool _disposed;

        /// <summary>默认日志目录</summary>
        public static readonly string DefaultDirectory = @"D:\IC-SCADA\logs\Operation log";

        public string LogDirectory => _logDirectory;

        public OperationLogger(string logDirectory = null)
        {
            _logDirectory = string.IsNullOrWhiteSpace(logDirectory)
                ? DefaultDirectory
                : logDirectory;
        }

        /// <summary>
        /// 更新日志目录（在服务器未运行时调用，或重建 writer 前调用）
        /// </summary>
        public void SetDirectory(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory)) return;
            _logDirectory = directory;
        }

        // ─────────────────────────────────────────────────
        // 公开写日志接口
        // ─────────────────────────────────────────────────

        /// <summary>记录客户端连接事件</summary>
        public void LogConnect(string clientIp)
            => Write(clientIp, "CONNECT", $"客户端连接  IP={clientIp}");

        /// <summary>记录客户端断开事件</summary>
        public void LogDisconnect(string clientIp)
            => Write(clientIp, "DISCONNECT", $"客户端断开  IP={clientIp}");

        /// <summary>记录键盘按下事件</summary>
        public void LogKeyDown(string clientIp, int keyCode, int scanCode, bool isExtended)
            => Write(clientIp, "KEY_DOWN",
                $"KeyCode={keyCode}  ScanCode={scanCode}  Extended={isExtended}  KeyName={ResolveKeyName(keyCode, scanCode)}");

        /// <summary>记录键盘弹起事件</summary>
        public void LogKeyUp(string clientIp, int keyCode, int scanCode, bool isExtended)
            => Write(clientIp, "KEY_UP",
                $"KeyCode={keyCode}  ScanCode={scanCode}  Extended={isExtended}  KeyName={ResolveKeyName(keyCode, scanCode)}");

        /// <summary>记录 Unicode 字符输入事件</summary>
        public void LogUnicode(string clientIp, int charCode, bool keyDown)
        {
            string ch = charCode > 0 ? ((char)charCode).ToString() : "?";
            Write(clientIp, keyDown ? "UNICODE_DOWN" : "UNICODE_UP",
                $"CharCode={charCode}  Char={ch}");
        }

        // ─────────────────────────────────────────────────
        // 内部实现
        // ─────────────────────────────────────────────────

        private void Write(string ip, string eventType, string detail)
        {
            if (_disposed || string.IsNullOrWhiteSpace(ip)) return;

            try
            {
                var writer = GetOrCreateWriter(ip);
                if (writer == null) return;

                string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{eventType,-14}] {detail}";
                lock (writer)
                {
                    writer.WriteLine(line);
                    writer.Flush();
                }
            }
            catch
            {
                // 日志写入失败不影响主流程
            }
        }

        private StreamWriter GetOrCreateWriter(string ip)
        {
            return _writers.GetOrAdd(ip, CreateWriter);
        }

        private StreamWriter CreateWriter(string ip)
        {
            try
            {
                Directory.CreateDirectory(_logDirectory);

                // 文件名：IP地址（冒号替换为点，避免非法字符）+ 日期.log
                string safeIp = ip.Replace(':', '.').Replace('/', '_');
                string date   = DateTime.Now.ToString("yyyyMMdd");
                string fileName = $"{safeIp}_{date}.log";
                string filePath = Path.Combine(_logDirectory, fileName);

                var writer = new StreamWriter(filePath, append: true, encoding: Encoding.UTF8)
                {
                    AutoFlush = false
                };

                // 写入文件头（仅首次打开时追加一个分隔符）
                writer.WriteLine($"===== 日志开始  {DateTime.Now:yyyy-MM-dd HH:mm:ss}  IP={ip} =====");
                writer.Flush();
                return writer;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 将 JS keyCode / scanCode 映射为可读键名（尽力而为）
        /// </summary>
        private static string ResolveKeyName(int keyCode, int scanCode)
        {
            // 常用键的可读名称
            switch (keyCode)
            {
                case 8:   return "Backspace";
                case 9:   return "Tab";
                case 13:  return "Enter";
                case 16:  return "Shift";
                case 17:  return "Ctrl";
                case 18:  return "Alt";
                case 19:  return "Pause";
                case 20:  return "CapsLock";
                case 27:  return "Escape";
                case 32:  return "Space";
                case 33:  return "PageUp";
                case 34:  return "PageDown";
                case 35:  return "End";
                case 36:  return "Home";
                case 37:  return "ArrowLeft";
                case 38:  return "ArrowUp";
                case 39:  return "ArrowRight";
                case 40:  return "ArrowDown";
                case 45:  return "Insert";
                case 46:  return "Delete";
                case 91:  return "LeftWin";
                case 92:  return "RightWin";
                case 144: return "NumLock";
                case 145: return "ScrollLock";
            }

            // 数字键 0-9
            if (keyCode >= 48 && keyCode <= 57)
                return ((char)keyCode).ToString();

            // 字母键 A-Z
            if (keyCode >= 65 && keyCode <= 90)
                return ((char)keyCode).ToString();

            // 数字小键盘
            if (keyCode >= 96 && keyCode <= 105)
                return $"Num{keyCode - 96}";

            // 功能键 F1-F12
            if (keyCode >= 112 && keyCode <= 123)
                return $"F{keyCode - 111}";

            return $"Unknown";
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            foreach (var kv in _writers)
            {
                try
                {
                    lock (kv.Value)
                    {
                        kv.Value.WriteLine($"===== 日志关闭  {DateTime.Now:yyyy-MM-dd HH:mm:ss} =====");
                        kv.Value.Flush();
                        kv.Value.Dispose();
                    }
                }
                catch { }
            }
            _writers.Clear();
        }
    }
}

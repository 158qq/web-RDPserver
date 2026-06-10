/*
    Input Injector - Handles keyboard and mouse input injection
    Based on Myrtille input handling concepts
*/

using System;
using System.Runtime.InteropServices;

namespace rpdServer
{
    public class InputInjector
    {
        #region P/Invoke

        [DllImport("user32.dll")]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)]
            public MOUSEINPUT mi;
            [FieldOffset(0)]
            public KEYBOARDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBOARDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        private const uint INPUT_MOUSE = 0;
        private const uint INPUT_KEYBOARD = 1;

        private const uint KEYEVENTF_KEYDOWN = 0x0000;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_SCANCODE = 0x0008;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const uint KEYEVENTF_UNICODE = 0x0004;

        private const uint MOUSEEVENTF_MOVE = 0x0001;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        private const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        private const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
        private const uint MOUSEEVENTF_WHEEL = 0x0800;
        private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;

        #endregion

        private int _screenWidth;
        private int _screenHeight;

        public InputInjector()
        {
            _screenWidth = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width;
            _screenHeight = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Height;
        }

        public void UpdateScreenSize(int width, int height)
        {
            _screenWidth = width;
            _screenHeight = height;
        }

        #region Keyboard

        public void SendKeyDown(int keyCode, bool isUnicode = false)
        {
            if (isUnicode)
            {
                SendUnicodeKey((char)keyCode, true);
            }
            else
            {
                SendScanCode(keyCode, true, false);
            }
        }

        public void SendKeyUp(int keyCode, bool isUnicode = false)
        {
            if (isUnicode)
            {
                SendUnicodeKey((char)keyCode, false);
            }
            else
            {
                SendScanCode(keyCode, false, false);
            }
        }

        public void SendScanCode(int scanCode, bool keyDown, bool extended)
        {
            var input = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBOARDINPUT
                    {
                        wScan = (ushort)scanCode,
                        dwFlags = KEYEVENTF_SCANCODE | (keyDown ? KEYEVENTF_KEYDOWN : KEYEVENTF_KEYUP)
                    }
                }
            };

            if (extended)
            {
                input.U.ki.dwFlags |= KEYEVENTF_EXTENDEDKEY;
            }

            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
        }

        public void SendUnicodeKey(char character, bool keyDown)
        {
            var input = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBOARDINPUT
                    {
                        wScan = character,
                        dwFlags = KEYEVENTF_UNICODE | (keyDown ? KEYEVENTF_KEYDOWN : KEYEVENTF_KEYUP)
                    }
                }
            };

            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
        }

        public void SendVirtualKey(ushort virtualKey, bool keyDown)
        {
            var input = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBOARDINPUT
                    {
                        wVk = virtualKey,
                        dwFlags = keyDown ? KEYEVENTF_KEYDOWN : KEYEVENTF_KEYUP
                    }
                }
            };

            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
        }

        #endregion

        #region Mouse

        public void MoveMouse(int x, int y)
        {
            SetCursorPos(x, y);
        }

        public void MoveMouseRelative(int deltaX, int deltaY)
        {
            var input = new INPUT
            {
                type = INPUT_MOUSE,
                U = new InputUnion
                {
                    mi = new MOUSEINPUT
                    {
                        dx = deltaX,
                        dy = deltaY,
                        dwFlags = MOUSEEVENTF_MOVE
                    }
                }
            };

            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
        }

        public void MouseLeftDown(int x, int y)
        {
            SetCursorPos(x, y);
            var input = new INPUT
            {
                type = INPUT_MOUSE,
                U = new InputUnion
                {
                    mi = new MOUSEINPUT
                    {
                        dwFlags = MOUSEEVENTF_LEFTDOWN
                    }
                }
            };
            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
        }

        public void MouseLeftUp(int x, int y)
        {
            SetCursorPos(x, y);
            var input = new INPUT
            {
                type = INPUT_MOUSE,
                U = new InputUnion
                {
                    mi = new MOUSEINPUT
                    {
                        dwFlags = MOUSEEVENTF_LEFTUP
                    }
                }
            };
            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
        }

        public void MouseRightDown(int x, int y)
        {
            SetCursorPos(x, y);
            var input = new INPUT
            {
                type = INPUT_MOUSE,
                U = new InputUnion
                {
                    mi = new MOUSEINPUT
                    {
                        dwFlags = MOUSEEVENTF_RIGHTDOWN
                    }
                }
            };
            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
        }

        public void MouseRightUp(int x, int y)
        {
            SetCursorPos(x, y);
            var input = new INPUT
            {
                type = INPUT_MOUSE,
                U = new InputUnion
                {
                    mi = new MOUSEINPUT
                    {
                        dwFlags = MOUSEEVENTF_RIGHTUP
                    }
                }
            };
            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
        }

        public void MouseMiddleDown(int x, int y)
        {
            SetCursorPos(x, y);
            var input = new INPUT
            {
                type = INPUT_MOUSE,
                U = new InputUnion
                {
                    mi = new MOUSEINPUT
                    {
                        dwFlags = MOUSEEVENTF_MIDDLEDOWN
                    }
                }
            };
            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
        }

        public void MouseMiddleUp(int x, int y)
        {
            SetCursorPos(x, y);
            var input = new INPUT
            {
                type = INPUT_MOUSE,
                U = new InputUnion
                {
                    mi = new MOUSEINPUT
                    {
                        dwFlags = MOUSEEVENTF_MIDDLEUP
                    }
                }
            };
            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
        }

        public void MouseWheel(int delta, int x, int y)
        {
            SetCursorPos(x, y);
            var input = new INPUT
            {
                type = INPUT_MOUSE,
                U = new InputUnion
                {
                    mi = new MOUSEINPUT
                    {
                        mouseData = (uint)delta,
                        dwFlags = MOUSEEVENTF_WHEEL
                    }
                }
            };
            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
        }

        #endregion

        #region Input Processing

        public void ProcessKeyboardInput(string input)
        {
            // Format: "keyCode-state" or "keyCode-state-extended"
            // state: 1 = down, 0 = up
            try
            {
                var parts = input.Split('-');
                if (parts.Length < 2) return;

                var keyCode = int.Parse(parts[0]);
                var keyDown = parts[1] == "1";
                var extended = parts.Length > 2 && parts[2] == "1";

                SendScanCode(keyCode, keyDown, extended);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("ProcessKeyboardInput error: {0}", ex.Message);
            }
        }

        public void ProcessUnicodeInput(string input)
        {
            // Format: "charCode-state"
            try
            {
                var parts = input.Split('-');
                if (parts.Length < 2) return;

                var charCode = int.Parse(parts[0]);
                var keyDown = parts[1] == "1";

                SendUnicodeKey((char)charCode, keyDown);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("ProcessUnicodeInput error: {0}", ex.Message);
            }
        }

        public void ProcessMouseMove(string input)
        {
            // Format: "x-y"
            try
            {
                var parts = input.Split('-');
                if (parts.Length < 2) return;

                var x = int.Parse(parts[0]);
                var y = int.Parse(parts[1]);

                MoveMouse(x, y);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("ProcessMouseMove error: {0}", ex.Message);
            }
        }

        public void ProcessMouseButton(string button, string input)
        {
            // Format: "down-x-y" where down is 1 or 0
            try
            {
                var parts = input.Split('-');
                if (parts.Length < 3) return;

                var down = parts[0] == "1";
                var x = int.Parse(parts[1]);
                var y = int.Parse(parts[2]);

                switch (button.ToLower())
                {
                    case "left":
                        if (down) MouseLeftDown(x, y);
                        else MouseLeftUp(x, y);
                        break;
                    case "right":
                        if (down) MouseRightDown(x, y);
                        else MouseRightUp(x, y);
                        break;
                    case "middle":
                        if (down) MouseMiddleDown(x, y);
                        else MouseMiddleUp(x, y);
                        break;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("ProcessMouseButton error: {0}", ex.Message);
            }
        }

        public void ProcessMouseWheel(string direction, string input)
        {
            // Format: "x-y"
            try
            {
                var parts = input.Split('-');
                if (parts.Length < 2) return;

                var x = int.Parse(parts[0]);
                var y = int.Parse(parts[1]);

                var delta = direction.ToLower() == "up" ? 120 : -120;
                MouseWheel(delta, x, y);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("ProcessMouseWheel error: {0}", ex.Message);
            }
        }

        #endregion
    }
}

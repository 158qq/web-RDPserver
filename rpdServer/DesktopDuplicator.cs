using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using SharpDX;
using SharpDX.DXGI;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Device = SharpDX.Direct3D11.Device;

namespace rpdServer
{
    public class DesktopDuplicator : IDisposable
    {
        private Device _device;
        private DeviceContext _context;
        private OutputDuplication _desktopDuplication;
        private OutputDescription _outputDesc;
        private int _outputWidth;
        private int _outputHeight;
        private Texture2D _stagingTexture;
        private Factory1 _factory;
        private bool _hasFrame;
        private bool _useFallback;

        public int Width => _outputWidth;
        public int Height => _outputHeight;
        public bool IsInitialized => _desktopDuplication != null || _useFallback;
        public bool UsingFallback => _useFallback;

        public void Initialize()
        {
            try
            {
                InitializeDxgi();
                Console.WriteLine("使用 DXGI Desktop Duplication");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"DXGI 初始化失败: {ex.Message}");
                Console.WriteLine("回退到 GDI+ BitBlt");
                InitializeFallback();
            }
        }

        public void InitializeForceFallback()
        {
            InitializeFallback();
        }

        private void InitializeDxgi()
        {
            _factory = new Factory1();
            var driverTypes = new[] { DriverType.Hardware, DriverType.Warp, DriverType.Reference };

            foreach (var driverType in driverTypes)
            {
                try
                {
                    InitializeWithDriver(driverType);
                    return;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"驱动类型 {driverType} 初始化失败: {ex.Message}");
                }
            }

            throw new Exception("无法初始化任何驱动类型的 D3D11 设备");
        }

        private void InitializeWithDriver(DriverType driverType)
        {
            var adapter = _factory.GetAdapter1(0);

            _device = new Device(driverType, DeviceCreationFlags.BgraSupport);
            _context = _device.ImmediateContext;

            using (var output = adapter.GetOutput(0))
            {
                _outputDesc = output.Description;
                _outputWidth = _outputDesc.DesktopBounds.Right - _outputDesc.DesktopBounds.Left;
                _outputHeight = _outputDesc.DesktopBounds.Bottom - _outputDesc.DesktopBounds.Top;

                Console.WriteLine($"显示器: {_outputDesc.DeviceName}");
                Console.WriteLine($"分辨率: {_outputWidth} x {_outputHeight}");
                Console.WriteLine($"驱动类型: {driverType}");

                using (var output1 = output.QueryInterface<Output1>())
                {
                    _desktopDuplication = output1.DuplicateOutput(_device);
                    if (_desktopDuplication == null)
                    {
                        throw new Exception("创建 Desktop Duplication 失败");
                    }
                }
            }

            CreateStagingTexture();
        }

        private void InitializeFallback()
        {
            _outputWidth = Screen.PrimaryScreen.Bounds.Width;
            _outputHeight = Screen.PrimaryScreen.Bounds.Height;
            _useFallback = true;

            Console.WriteLine($"使用 GDI+ 回退方案");
            Console.WriteLine($"分辨率: {_outputWidth} x {_outputHeight}");
        }

        private void CreateStagingTexture()
        {
            var desc = new Texture2DDescription
            {
                Width = _outputWidth,
                Height = _outputHeight,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Staging,
                BindFlags = BindFlags.None,
                CpuAccessFlags = CpuAccessFlags.Read,
                OptionFlags = ResourceOptionFlags.None
            };

            _stagingTexture = new Texture2D(_device, desc);
        }

        public Bitmap CaptureFrame()
        {
            if (_useFallback)
            {
                return CaptureFrameGdi();
            }

            if (_desktopDuplication == null)
            {
                throw new InvalidOperationException("Desktop Duplication 未初始化");
            }

            if (_hasFrame)
            {
                _desktopDuplication.ReleaseFrame();
                _hasFrame = false;
            }

            SharpDX.DXGI.Resource desktopResource;
            OutputDuplicateFrameInformation frameInfo;

            try
            {
                _desktopDuplication.AcquireNextFrame(50, out frameInfo, out desktopResource);
                _hasFrame = true;
            }
            catch (SharpDXException ex)
            {
                if (ex.ResultCode == SharpDX.DXGI.ResultCode.WaitTimeout)
                {
                    return null;
                }
                if (ex.ResultCode == SharpDX.DXGI.ResultCode.AccessLost ||
                    ex.ResultCode == SharpDX.DXGI.ResultCode.DeviceRemoved)
                {
                    Console.WriteLine("检测到设备丢失，切换到 GDI+ 回退方案");
                    InitializeFallback();
                    return CaptureFrameGdi();
                }
                throw new Exception($"获取帧失败: {ex.Message} (错误码: {ex.ResultCode})");
            }

            if (desktopResource == null)
            {
                return null;
            }

            Bitmap bitmap = null;
            try
            {
                using (var desktopTexture = desktopResource.QueryInterface<Texture2D>())
                {
                    _context.CopyResource(_stagingTexture, desktopTexture);
                    bitmap = ReadTextureToBitmap();
                }
            }
            finally
            {
                desktopResource?.Dispose();
            }

            if (IsBitmapEmpty(bitmap))
            {
                Console.WriteLine("DXGI 捕获到空白画面，切换到 GDI+ 回退方案");
                InitializeFallback();
                return CaptureFrameGdi();
            }

            return bitmap;
        }

        private bool IsBitmapEmpty(Bitmap bitmap)
        {
            if (bitmap == null) return true;
            
            // 检查几个关键点是否全黑
            int step = Math.Max(1, bitmap.Width / 10);
            for (int y = 0; y < bitmap.Height; y += step)
            {
                for (int x = 0; x < bitmap.Width; x += step)
                {
                    var pixel = bitmap.GetPixel(x, y);
                    if (pixel.R != 0 || pixel.G != 0 || pixel.B != 0)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        private Bitmap CaptureFrameGdi()
        {
            IntPtr screenDC = GetDC(IntPtr.Zero);
            IntPtr memDC = CreateCompatibleDC(screenDC);
            IntPtr hBitmap = CreateCompatibleBitmap(screenDC, _outputWidth, _outputHeight);
            IntPtr oldBitmap = SelectObject(memDC, hBitmap);

            BitBlt(memDC, 0, 0, _outputWidth, _outputHeight, screenDC, 0, 0, 0x00CC0020);

            SelectObject(memDC, oldBitmap);
            DeleteDC(memDC);
            ReleaseDC(IntPtr.Zero, screenDC);

            var bitmap = Image.FromHbitmap(hBitmap);
            DeleteObject(hBitmap);

            return bitmap;
        }

        private Bitmap ReadTextureToBitmap()
        {
            var mappedResource = _context.MapSubresource(_stagingTexture, 0, MapMode.Read, SharpDX.Direct3D11.MapFlags.None);

            try
            {
                var bitmap = new Bitmap(_outputWidth, _outputHeight, PixelFormat.Format32bppArgb);

                var bmpData = bitmap.LockBits(
                    new System.Drawing.Rectangle(0, 0, _outputWidth, _outputHeight),
                    ImageLockMode.WriteOnly,
                    PixelFormat.Format32bppArgb
                );

                try
                {
                    int srcStride = mappedResource.RowPitch;
                    int dstStride = bmpData.Stride;
                    int rowBytes = _outputWidth * 4;

                    unsafe
                    {
                        byte* srcPtr = (byte*)mappedResource.DataPointer;
                        byte* dstPtr = (byte*)bmpData.Scan0;

                        for (int y = 0; y < _outputHeight; y++)
                        {
                            System.Buffer.MemoryCopy(srcPtr, dstPtr, rowBytes, rowBytes);
                            srcPtr += srcStride;
                            dstPtr += dstStride;
                        }
                    }
                }
                finally
                {
                    bitmap.UnlockBits(bmpData);
                }

                return bitmap;
            }
            finally
            {
                _context.UnmapSubresource(_stagingTexture, 0);
            }
        }

        public void CaptureAndSave(string filePath)
        {
            Bitmap bitmap = null;
            int attempts = 0;
            const int maxAttempts = 10;

            while (bitmap == null && attempts < maxAttempts)
            {
                bitmap = CaptureFrame();
                attempts++;
            }

            if (bitmap == null)
            {
                throw new Exception("无法捕获屏幕画面");
            }

            try
            {
                var directory = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                bitmap.Save(filePath, System.Drawing.Imaging.ImageFormat.Png);
                Console.WriteLine($"截图已保存: {filePath}");
            }
            finally
            {
                bitmap.Dispose();
            }
        }

        public void Dispose()
        {
            _stagingTexture?.Dispose();
            _desktopDuplication?.Dispose();
            _context?.Dispose();
            _device?.Dispose();
            _factory?.Dispose();
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleBitmap(IntPtr hDC, int nWidth, int nHeight);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight, IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);
    }
}

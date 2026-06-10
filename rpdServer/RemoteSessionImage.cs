/*
    Based on Myrtille: A native HTML4/5 Remote Desktop Protocol client.
    Copyright(c) 2014-2021 Cedric Coste
    Licensed under the Apache License, Version 2.0
*/

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace rpdServer
{
    public enum RemoteSessionImageFormat
    {
        JPEG = 0
    }

    public class RemoteSessionImage
    {
        public int Idx;
        public int PosX;
        public int PosY;
        public int Width;
        public int Height;
        public RemoteSessionImageFormat Format;
        public int Quality;
        public bool Fullscreen;
        public byte[] Data;
        public long Timestamp;

        private static ImageCodecInfo _jpegCodec;

        static RemoteSessionImage()
        {
            _jpegCodec = GetEncoder(System.Drawing.Imaging.ImageFormat.Jpeg);
        }

        public static RemoteSessionImage FromBitmap(Bitmap bitmap, int idx, int quality = 70)
        {
            using (var ms = new MemoryStream())
            {
                var encoderParams = new EncoderParameters(1);
                encoderParams.Param[0] = new EncoderParameter(Encoder.Quality, quality);
                bitmap.Save(ms, _jpegCodec, encoderParams);

                return new RemoteSessionImage
                {
                    Idx = idx,
                    PosX = 0,
                    PosY = 0,
                    Width = bitmap.Width,
                    Height = bitmap.Height,
                    Format = RemoteSessionImageFormat.JPEG,
                    Quality = quality,
                    Fullscreen = true,
                    Data = ms.ToArray(),
                    Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                };
            }
        }

        public static RemoteSessionImage FromBitmapResized(Bitmap bitmap, int idx, int maxWidth, int maxHeight, int quality = 70)
        {
            float scale = Math.Min((float)maxWidth / bitmap.Width, (float)maxHeight / bitmap.Height);
            
            if (scale >= 1.0f)
            {
                return FromBitmap(bitmap, idx, quality);
            }

            int newWidth = (int)(bitmap.Width * scale);
            int newHeight = (int)(bitmap.Height * scale);

            using (var resized = new Bitmap(newWidth, newHeight))
            {
                using (var g = Graphics.FromImage(resized))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Low;
                    g.DrawImage(bitmap, 0, 0, newWidth, newHeight);
                }

                return FromBitmap(resized, idx, quality);
            }
        }

        private static ImageCodecInfo GetEncoder(System.Drawing.Imaging.ImageFormat format)
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageDecoders();
            foreach (ImageCodecInfo codec in codecs)
            {
                if (codec.FormatID == format.Guid)
                {
                    return codec;
                }
            }
            return null;
        }

        public byte[] ToBinary()
        {
            using (var memoryStream = new MemoryStream())
            {
                memoryStream.Write(System.BitConverter.GetBytes(0), 0, 4);
                memoryStream.Write(System.BitConverter.GetBytes(Idx), 0, 4);
                memoryStream.Write(System.BitConverter.GetBytes(PosX), 0, 4);
                memoryStream.Write(System.BitConverter.GetBytes(PosY), 0, 4);
                memoryStream.Write(System.BitConverter.GetBytes(Width), 0, 4);
                memoryStream.Write(System.BitConverter.GetBytes(Height), 0, 4);
                memoryStream.Write(System.BitConverter.GetBytes((int)Format), 0, 4);
                memoryStream.Write(System.BitConverter.GetBytes(Quality), 0, 4);
                memoryStream.Write(System.BitConverter.GetBytes(Fullscreen ? 1 : 0), 0, 4);
                memoryStream.Write(System.BitConverter.GetBytes(Timestamp), 0, 8);
                memoryStream.Write(Data, 0, Data.Length);
                return memoryStream.ToArray();
            }
        }

        public string ToText()
        {
            return Idx + "," + PosX + "," + PosY + "," + Width + "," + Height + "," +
                   Format.ToString().ToLower() + "," + Quality + "," +
                   Fullscreen.ToString().ToLower() + "," + System.Convert.ToBase64String(Data);
        }
    }
}
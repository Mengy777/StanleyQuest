using System;
using UnityEngine;

namespace OfficeQuest
{
    // Local JPEG frames keep the opening visible if the device video decoder fails.
    public sealed class IntroFrames : IDisposable
    {
        private byte[] data;
        private int[] offsets, lengths;
        private float fps;
        private int shown = -1;
        public Texture2D Texture { get; private set; }

        public static bool ValidHeader(byte[] bytes)
        {
            return bytes != null && bytes.Length >= 12 &&
                bytes[0] == 'S' && bytes[1] == 'Q' && bytes[2] == 'F' && bytes[3] == '1' &&
                BitConverter.ToInt32(bytes, 4) > 0 && BitConverter.ToInt32(bytes, 4) < 10000 &&
                BitConverter.ToSingle(bytes, 8) > 0 && BitConverter.ToSingle(bytes, 8) <= 60;
        }

        public bool Load()
        {
            var asset = Resources.Load<TextAsset>("StoryVideo/intro-frames");
            if (asset == null) return false;
            data = asset.bytes;
            Resources.UnloadAsset(asset);
            if (!ValidHeader(data)) return false;
            int count = BitConverter.ToInt32(data, 4);
            fps = BitConverter.ToSingle(data, 8);
            offsets = new int[count]; lengths = new int[count];
            int pos = 12;
            for (int i = 0; i < count; i++)
            {
                if (pos > data.Length - 4) return false;
                int length = BitConverter.ToInt32(data, pos);
                pos += 4;
                if (length < 4 || length > data.Length - pos) return false;
                offsets[i] = pos; lengths[i] = length; pos += length;
            }
            Texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            Texture.wrapMode = TextureWrapMode.Clamp;
            return Show(0);
        }

        public bool Show(float seconds)
        {
            if (Texture == null || offsets == null) return false;
            int index = Mathf.Clamp((int)(Mathf.Max(0, seconds) * fps), 0, offsets.Length - 1);
            if (index == shown) return true;
            byte[] frame = new byte[lengths[index]];
            Buffer.BlockCopy(data, offsets[index], frame, 0, frame.Length);
            if (!ImageConversion.LoadImage(Texture, frame, false)) return false;
            shown = index;
            return true;
        }

        public void Dispose()
        {
            if (Texture != null) UnityEngine.Object.Destroy(Texture);
            Texture = null; data = null; offsets = lengths = null; shown = -1;
        }
    }
}

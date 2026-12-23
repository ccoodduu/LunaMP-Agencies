using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace LmpCommon.Craft
{
    /// <summary>
    /// A craft on its way: the text of the craft file, compressed.
    /// </summary>
    public static class CraftText
    {
        /// <summary>A part of a stock craft has about 1.7 KB of text, which becomes 170 bytes.</summary>
        public const int MaxPacked = 2 * 1024 * 1024;
        private const int MaxText = 40 * 1024 * 1024;

        public static byte[] Pack(string text)
        {
            using (var packed = new MemoryStream())
            {
                using (var deflate = new DeflateStream(packed, CompressionMode.Compress, true))
                {
                    var bytes = Encoding.UTF8.GetBytes(text);
                    deflate.Write(bytes, 0, bytes.Length);
                }
                return packed.ToArray();
            }
        }

        public static string Unpack(byte[] packed, int count)
        {
            using (var text = new MemoryStream())
            using (var deflate = new DeflateStream(new MemoryStream(packed, 0, count), CompressionMode.Decompress))
            {
                var buffer = new byte[64 * 1024];
                int read;
                while ((read = deflate.Read(buffer, 0, buffer.Length)) > 0)
                {
                    text.Write(buffer, 0, read);
                    if (text.Length > MaxText) throw new InvalidDataException("The craft is too large");
                }
                return Encoding.UTF8.GetString(text.GetBuffer(), 0, (int)text.Length);
            }
        }
    }
}

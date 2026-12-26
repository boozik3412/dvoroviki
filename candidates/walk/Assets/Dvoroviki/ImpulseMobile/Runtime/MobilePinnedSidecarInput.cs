#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Dvoroviki.ImpulseMobile
{
    // Small shared boundary for the three pinned numeric sidecars; no general archive API.
    public static class MobilePinnedSidecarInput
    {
        private const int MaximumRawBytes = 6 * 1024 * 1024;
        private static readonly uint[] CrcTable = BuildCrcTable();

        public static byte[] ReadPinnedFile(string root, string name,
            int maximumBytes, string expectedSha256)
        {
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root) ||
                string.IsNullOrWhiteSpace(name) || name.IndexOfAny(new[] { '/', '\\' }) >= 0 ||
                name == "." || name == ".." || !ValidSha(expectedSha256))
                throw new MobilePackageException(MobileLoadFailure.InvalidArgument);
            string resolved;
            try { resolved = Path.GetFullPath(root); }
            catch (Exception error) when (error is ArgumentException || error is NotSupportedException)
            { throw new MobilePackageException(MobileLoadFailure.InvalidArgument); }
            string path = Path.GetFullPath(Path.Combine(resolved, name));
            if (!path.StartsWith(resolved + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new MobilePackageException(MobileLoadFailure.UnsafePath);
            DirectoryInfo? cursor = new DirectoryInfo(resolved);
            if (!cursor.Exists) throw new MobilePackageException(MobileLoadFailure.MissingFile);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new MobilePackageException(MobileLoadFailure.UnsafePath);
                cursor = cursor.Parent;
            }
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists) throw new MobilePackageException(MobileLoadFailure.MissingFile);
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new MobilePackageException(MobileLoadFailure.UnsafePath);
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite);
                return ReadBoundedStream(stream, maximumBytes, expectedSha256);
            }
            catch (MobilePackageException) { throw; }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            { throw new MobilePackageException(MobileLoadFailure.IoFailure); }
        }

        // Caller retains the stream. A controlled-growth stream can exercise the EOF probe.
        public static byte[] ReadBoundedStream(Stream input, int maximumBytes,
            string expectedSha256)
        {
            if (input == null || !input.CanRead || !ValidSha(expectedSha256) ||
                maximumBytes < 1 || maximumBytes > MaximumRawBytes)
                throw new MobilePackageException(MobileLoadFailure.InvalidArgument);
            try
            {
                long length = input.Length;
                if (length < 1 || length > maximumBytes)
                    throw new MobilePackageException(MobileLoadFailure.FileSize);
                var bytes = new byte[checked((int)length)];
                int offset = 0;
                while (offset < bytes.Length)
                {
                    int count = input.Read(bytes, offset, bytes.Length - offset);
                    if (count <= 0) throw new MobilePackageException(MobileLoadFailure.FileSize);
                    offset += count;
                }
                if (input.ReadByte() != -1)
                    throw new MobilePackageException(MobileLoadFailure.FileSize);
                using SHA256 sha = SHA256.Create();
                string actual = BitConverter.ToString(sha.ComputeHash(bytes))
                    .Replace("-", string.Empty);
                if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new MobilePackageException(MobileLoadFailure.HashMismatch);
                return bytes;
            }
            catch (MobilePackageException) { throw; }
            catch (Exception error) when (error is IOException ||
                error is NotSupportedException || error is OverflowException)
            { throw new MobilePackageException(MobileLoadFailure.IoFailure); }
        }

        public static byte[] InflateSingleMember(byte[] compressed, int expectedRawBytes)
        {
            if (compressed == null || expectedRawBytes < 1 ||
                expectedRawBytes > MaximumRawBytes)
                throw new MobilePackageException(MobileLoadFailure.InvalidArgument);
            if (!BitConverter.IsLittleEndian)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            int headerEnd = ReadGzipHeader(compressed);
            int trailerStart = compressed.Length - 8;
            if (headerEnd >= trailerStart)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            var raw = new byte[expectedRawBytes];
            try
            {
                using var slice = new OneByteSliceStream(compressed, headerEnd, trailerStart);
                using var deflate = new DeflateStream(slice, CompressionMode.Decompress, true);
                int offset = 0;
                while (offset < raw.Length)
                {
                    int count = deflate.Read(raw, offset, raw.Length - offset);
                    if (count <= 0) throw new MobilePackageException(MobileLoadFailure.FileSize);
                    offset += count;
                }
                if (deflate.ReadByte() != -1)
                    throw new MobilePackageException(MobileLoadFailure.FileSize);
                if (slice.BytesRead != trailerStart - headerEnd)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            }
            catch (MobilePackageException) { throw; }
            catch (InvalidDataException)
            { throw new MobilePackageException(MobileLoadFailure.SchemaMismatch); }
            catch (IOException)
            { throw new MobilePackageException(MobileLoadFailure.IoFailure); }
            uint expectedCrc = BitConverter.ToUInt32(compressed, trailerStart);
            uint expectedSize = BitConverter.ToUInt32(compressed, trailerStart + 4);
            if (expectedSize != (uint)raw.Length || expectedCrc != Crc32(raw, 0, raw.Length))
                throw new MobilePackageException(MobileLoadFailure.HashMismatch);
            return raw;
        }

        private static int ReadGzipHeader(byte[] compressed)
        {
            if (compressed.Length < 18 || compressed[0] != 0x1f ||
                compressed[1] != 0x8b || compressed[2] != 8)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            byte flags = compressed[3];
            if ((flags & 0xe0) != 0)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            int position = 10;
            int trailerStart = compressed.Length - 8;
            if ((flags & 0x04) != 0)
            {
                if (position > trailerStart - 2)
                    throw new MobilePackageException(MobileLoadFailure.FileSize);
                int extraBytes = BitConverter.ToUInt16(compressed, position);
                position += 2;
                if (position > trailerStart - extraBytes)
                    throw new MobilePackageException(MobileLoadFailure.FileSize);
                position += extraBytes;
            }
            if ((flags & 0x08) != 0) position = SkipZeroTerminated(compressed, position, trailerStart);
            if ((flags & 0x10) != 0) position = SkipZeroTerminated(compressed, position, trailerStart);
            if ((flags & 0x02) != 0)
            {
                if (position > trailerStart - 2)
                    throw new MobilePackageException(MobileLoadFailure.FileSize);
                ushort declared = BitConverter.ToUInt16(compressed, position);
                if (declared != (ushort)(Crc32(compressed, 0, position) & 0xffff))
                    throw new MobilePackageException(MobileLoadFailure.HashMismatch);
                position += 2;
            }
            return position;
        }

        private static int SkipZeroTerminated(byte[] data, int offset, int end)
        {
            while (offset < end)
                if (data[offset++] == 0) return offset;
            throw new MobilePackageException(MobileLoadFailure.FileSize);
        }

        private static uint Crc32(byte[] bytes, int offset, int length)
        {
            uint crc = 0xffffffffu;
            for (int index = offset; index < offset + length; index++)
                crc = CrcTable[(int)((crc ^ bytes[index]) & 0xffu)] ^ (crc >> 8);
            return ~crc;
        }

        private static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (int index = 0; index < table.Length; index++)
            {
                uint value = (uint)index;
                for (int bit = 0; bit < 8; bit++)
                    value = (value & 1u) != 0u ? 0xedb88320u ^ (value >> 1) : value >> 1;
                table[index] = value;
            }
            return table;
        }

        private static bool ValidSha(string? value)
        {
            if (value == null || value.Length != 64) return false;
            foreach (char digit in value)
                if (!(digit >= '0' && digit <= '9') && !(digit >= 'a' && digit <= 'f') &&
                    !(digit >= 'A' && digit <= 'F')) return false;
            return true;
        }

        private sealed class OneByteSliceStream : Stream
        {
            private readonly byte[] bytes;
            private readonly int end;
            private readonly int first;
            private int cursor;

            public OneByteSliceStream(byte[] bytes, int first, int end)
            { this.bytes = bytes; this.first = first; this.end = end; cursor = first; }
            public int BytesRead => cursor - first;
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override int Read(byte[] buffer, int offset, int count)
            {
                if (buffer == null || offset < 0 || count < 0 ||
                    offset > buffer.Length - count) throw new ArgumentOutOfRangeException();
                if (count == 0 || cursor >= end) return 0;
                buffer[offset] = bytes[cursor++];
                return 1;
            }
            public override int ReadByte() => cursor < end ? bytes[cursor++] : -1;
            public override int Read(Span<byte> buffer)
            {
                if (buffer.Length == 0 || cursor >= end) return 0;
                buffer[0] = bytes[cursor++];
                return 1;
            }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) =>
                throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) =>
                throw new NotSupportedException();
        }
    }
}

using System;
using System.IO;
using Xunit;

namespace VectorRumble.Tests
{
    public class WavStreamTests
    {
        // what Android gives for a file in the app: it can only be read forward, with no length or position
        sealed class ForwardOnlyStream : Stream
        {
            readonly Stream inner;
            public ForwardOnlyStream(Stream inner) => this.inner = inner;
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override void Flush() { }
        }

        [Fact]
        public void A_clip_is_read_from_a_stream_that_cannot_seek()
        {
            var bytes = new MemoryStream();
            var w = new BinaryWriter(bytes);
            w.Write("RIFF".ToCharArray()); w.Write(40); w.Write("WAVE".ToCharArray());
            w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(22050); w.Write(44100); w.Write((short)2); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(4); w.Write(new byte[] { 1, 2, 3, 4 });
            bytes.Position = 0;

            var wav = PositionalSounds.ReadWav(new ForwardOnlyStream(bytes));

            Assert.Equal(22050, wav.SampleRate);
            Assert.Equal(new byte[] { 1, 2, 3, 4 }, wav.Samples);
        }
    }
}

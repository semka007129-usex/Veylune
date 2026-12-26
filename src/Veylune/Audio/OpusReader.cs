using Concentus;
using Concentus.Oggfile;
using NAudio.Wave;

namespace Veylune.Audio;

/// <summary>
/// Чтение Ogg Opus (.opus, а также .ogg с Opus внутри — голосовые WhatsApp/Telegram, музыка из мессенджеров).
/// Встроенный в Windows декодер Opus не поддерживает, поэтому используется Concentus (C#, лицензия MIT).
/// Выход — PCM 16 бит, 48 кГц, стерео.
/// </summary>
public sealed class OpusReader : WaveStream
{
    readonly FileStream _fs;
    readonly OpusOggReadStream _ogg;
    readonly WaveFormat _fmt = new(48000, 16, 2);
    byte[] _pending = [];
    int _pendPos;
    long _position;

    public OpusReader(string path)
    {
        _fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        try
        {
            var head = new byte[4];
            if (_fs.Read(head, 0, 4) != 4 || head[0] != 'O' || head[1] != 'g' || head[2] != 'g' || head[3] != 'S')
                throw new InvalidDataException("Not an Ogg file");
            _fs.Position = 0;
            var decoder = OpusCodecFactory.CreateDecoder(48000, 2);
            _ogg = new OpusOggReadStream(decoder, _fs);
            if (!_ogg.HasNextPacket)
                throw new InvalidDataException(_ogg.LastError ?? "Not an Opus stream");
        }
        catch
        {
            _fs.Dispose();
            throw;
        }
    }

    public override WaveFormat WaveFormat => _fmt;

    public override long Length
    {
        get
        {
            var bytes = (long)(_ogg.TotalTime.TotalSeconds * _fmt.AverageBytesPerSecond);
            return bytes - bytes % _fmt.BlockAlign;
        }
    }

    public override long Position
    {
        get => _position;
        set
        {
            var t = TimeSpan.FromSeconds((double)value / _fmt.AverageBytesPerSecond);
            if (_ogg.CanSeek) _ogg.SeekTo(t);
            _pending = [];
            _pendPos = 0;
            _position = value - value % _fmt.BlockAlign;
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var written = 0;
        while (written < count)
        {
            if (_pendPos >= _pending.Length)
            {
                if (!_ogg.HasNextPacket) break;
                var pcm = _ogg.DecodeNextPacket();
                if (pcm is null || pcm.Length == 0) continue;
                _pending = new byte[pcm.Length * 2];
                Buffer.BlockCopy(pcm, 0, _pending, 0, _pending.Length);
                _pendPos = 0;
            }
            var n = Math.Min(count - written, _pending.Length - _pendPos);
            Buffer.BlockCopy(_pending, _pendPos, buffer, offset + written, n);
            _pendPos += n;
            written += n;
        }
        _position += written;
        return written;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _fs.Dispose();
        base.Dispose(disposing);
    }
}

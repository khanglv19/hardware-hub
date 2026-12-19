using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Dispatching;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using ZXing;
using ZXing.Common;

namespace HardwareHub.App.Services;

/// <summary>
/// Quét mã vạch bằng webcam (thay máy quét khi chưa có thiết bị thật): đọc khung hình từ camera,
/// giải mã bằng ZXing (EAN-13/8, UPC, Code 128/39, QR). Mỗi mã chỉ báo một lần trong <see cref="RepeatDelay"/>.
/// </summary>
public sealed partial class CameraBarcodeScanner : IAsyncDisposable
{
    private static readonly TimeSpan DecodeInterval = TimeSpan.FromMilliseconds(120);
    private static readonly TimeSpan RepeatDelay = TimeSpan.FromSeconds(1.5);

    private readonly DispatcherQueue _ui = DispatcherQueue.GetForCurrentThread();
    private readonly BarcodeReaderGeneric _reader = new()
    {
        AutoRotate = true,
        Options = new DecodingOptions
        {
            TryHarder = true,
            TryInverted = true,
            PossibleFormats =
            [
                BarcodeFormat.EAN_13, BarcodeFormat.EAN_8, BarcodeFormat.UPC_A, BarcodeFormat.UPC_E,
                BarcodeFormat.CODE_128, BarcodeFormat.CODE_39, BarcodeFormat.ITF, BarcodeFormat.QR_CODE,
            ],
        },
    };

    private MediaCapture? _capture;
    private MediaFrameReader? _frames;
    private byte[] _buffer = [];
    private int _busy;
    private DateTime _lastDecode;
    private string? _lastCode;
    private DateTime _lastCodeAt;

    /// <summary>Đọc được mã (gọi trên luồng giao diện).</summary>
    public event Action<string>? Detected;

    public bool IsRunning => _frames is not null;

    /// <summary>Mở camera, trả nguồn hình để hiện xem trước trên MediaPlayerElement.</summary>
    public async Task<MediaSource> StartAsync()
    {
        if (_capture is not null) await StopAsync();

        var groups = await MediaFrameSourceGroup.FindAllAsync();
        var (group, info) = groups
            .SelectMany(g => g.SourceInfos.Select(i => (Group: g, Info: i)))
            .Where(x => x.Info.SourceKind == MediaFrameSourceKind.Color)
            .OrderByDescending(x => x.Info.MediaStreamType == MediaStreamType.VideoPreview)
            .FirstOrDefault();
        if (group is null) throw new InvalidOperationException("Không tìm thấy camera trên máy.");

        _capture = new MediaCapture();
        try
        {
            await _capture.InitializeAsync(new MediaCaptureInitializationSettings
            {
                SourceGroup = group,
                SharingMode = MediaCaptureSharingMode.ExclusiveControl,
                MemoryPreference = MediaCaptureMemoryPreference.Cpu,
                StreamingCaptureMode = StreamingCaptureMode.Video,
            });
        }
        catch (UnauthorizedAccessException)
        {
            await StopAsync();
            throw new InvalidOperationException(
                "Windows đang chặn camera. Vào Settings > Privacy & security > Camera, bật \"Let desktop apps access your camera\".");
        }

        var source = _capture.FrameSources[info.Id];
        // Ưu tiên khung lớn nhất tới 1920 px ngang: camera laptop thường mờ khi đưa gần,
        // nhiều điểm ảnh hơn thì vạch của mã vẫn đủ dày để đọc.
        var format = source.SupportedFormats
            .Where(f => f.VideoFormat.Width is >= 640 and <= 1920)
            .OrderByDescending(f => f.VideoFormat.Width)
            .ThenByDescending(f => f.FrameRate.Denominator == 0 ? 0 : (double)f.FrameRate.Numerator / f.FrameRate.Denominator)
            .FirstOrDefault();
        if (format is not null) await source.SetFormatAsync(format);

        _frames = await _capture.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Bgra8);
        _frames.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
        _frames.FrameArrived += OnFrameArrived;
        await _frames.StartAsync();
        return MediaSource.CreateFromMediaFrameSource(source);
    }

    public async Task StopAsync()
    {
        if (_frames is { } frames)
        {
            frames.FrameArrived -= OnFrameArrived;
            try { await frames.StopAsync(); } catch (Exception) { /* camera đã bị rút */ }
            frames.Dispose();
            _frames = null;
        }
        _capture?.Dispose();
        _capture = null;
    }

    private async void OnFrameArrived(MediaFrameReader sender, MediaFrameArrivedEventArgs args)
    {
        if (DateTime.UtcNow - _lastDecode < DecodeInterval || Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            _lastDecode = DateTime.UtcNow;
            using var frame = sender.TryAcquireLatestFrame();
            if (frame?.VideoMediaFrame is not { } video) return;
            // Có camera chỉ trả khung trên GPU (Direct3DSurface), không có SoftwareBitmap: chép về bộ nhớ thường để đọc.
            using var copied = video.SoftwareBitmap is null && video.Direct3DSurface is { } surface
                ? await SoftwareBitmap.CreateCopyFromSurfaceAsync(surface, BitmapAlphaMode.Ignore)
                : null;
            if ((video.SoftwareBitmap ?? copied) is not { } bitmap) return;
            using var bgra = bitmap.BitmapPixelFormat == BitmapPixelFormat.Bgra8 ? null : SoftwareBitmap.Convert(bitmap, BitmapPixelFormat.Bgra8);
            var image = bgra ?? bitmap;
            var size = image.PixelWidth * image.PixelHeight * 4;
            if (_buffer.Length != size) _buffer = new byte[size];
            image.CopyToBuffer(_buffer.AsBuffer());

            var result = _reader.Decode(new RGBLuminanceSource(_buffer, image.PixelWidth, image.PixelHeight, RGBLuminanceSource.BitmapFormat.BGRA32));
            if (result?.Text is not { Length: > 0 } code) return;
            var now = DateTime.UtcNow;
            if (code == _lastCode && now - _lastCodeAt < RepeatDelay) return;
            _lastCode = code;
            _lastCodeAt = now;
            _ui.TryEnqueue(() => Detected?.Invoke(code));
        }
        catch (Exception)
        {
            // Bỏ khung lỗi, đọc khung sau.
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}

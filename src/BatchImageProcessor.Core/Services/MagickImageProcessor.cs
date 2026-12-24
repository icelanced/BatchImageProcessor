using System.Diagnostics;
using BatchImageProcessor.Core.Interfaces;
using BatchImageProcessor.Core.Models;
using ImageMagick;

namespace BatchImageProcessor.Core.Services;

internal static class MagickImageProcessor
{
    public static FileResult Process(BatchFileRequest file, BatchSession session, IReadOnlyList<IImageOperation> operations,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var format = ResolveFormat(file.OutputPath);

        var stopwatch = Stopwatch.StartNew();
        var original = new FileInfo(file.InputPath);
        long originalBytes = original.Length;
        var (created, modified) = (original.CreationTimeUtc, original.LastWriteTimeUtc);
        string directory = Directory.CreateDirectory(Path.GetDirectoryName(file.OutputPath)!).FullName;
        string temporaryPath = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");

        try
        {
            using var input = File.OpenRead(file.InputPath);
            using var images = new MagickImageCollection(input, new MagickReadSettings { Format = ResolveFormat(file.InputPath) });
            if (images.Count == 0)
                throw new InvalidDataException("Изображение не содержит страниц.");
            if (images.Count > 1 && format != MagickFormat.Tiff)
                throw new NotSupportedException("Для многостраничного изображения выберите TIFF.");

            foreach (var image in images)
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var operation in operations)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    operation.Execute(image);
                }

                image.Format = format;
                if (format == MagickFormat.Tiff)
                    ConfigureTiff(image, session);
                else if (format == MagickFormat.Jpeg)
                    ConfigureJpeg(image, session.JpegQuality);
            }

            // TIFF-кодек перечитывает таблицы страниц при записи многостраничного файла.
            cancellationToken.ThrowIfCancellationRequested();
            using (var output = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.ReadWrite))
                images.Write(output, format);

            cancellationToken.ThrowIfCancellationRequested();
            long outputBytes = new FileInfo(temporaryPath).Length;
            if (session.PreserveDates)
            {
                File.SetCreationTimeUtc(temporaryPath, created);
                File.SetLastWriteTimeUtc(temporaryPath, modified);
            }

            // Переименование в той же папке публикует только готовый файл.
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, file.OutputPath, overwrite: false);
            return new FileResult(file, FileStatus.Succeeded, originalBytes,
                outputBytes, images.Count, stopwatch.Elapsed);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static MagickFormat ResolveFormat(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => MagickFormat.Jpeg,
            ".png" => MagickFormat.Png,
            ".bmp" => MagickFormat.Bmp,
            ".tif" or ".tiff" => MagickFormat.Tiff,
            ".webp" => MagickFormat.WebP,
            _ => throw new NotSupportedException("Неподдерживаемое расширение файла.")
        };

    private static void ConfigureTiff(IMagickImage<ushort> image, BatchSession session)
    {
        image.Settings.Compression = session.Compression switch
        {
            TiffCompression.None => CompressionMethod.NoCompression,
            TiffCompression.Lzw => CompressionMethod.LZW,
            TiffCompression.Deflate => CompressionMethod.Zip,
            TiffCompression.Jpeg => CompressionMethod.JPEG,
            TiffCompression.Rle => CompressionMethod.RLE,
            _ => throw new ArgumentOutOfRangeException(nameof(session))
        };

        // TIFF-кодек ImageMagick использует десятки Quality как уровень Deflate.
        if (session.Compression == TiffCompression.Deflate)
            image.Quality = (uint)(session.DeflateLevel * 10);
        if (session.Compression == TiffCompression.Jpeg)
            ConfigureJpeg(image, session.JpegQuality);
    }

    private static void ConfigureJpeg(IMagickImage<ushort> image, int quality)
    {
        image.BackgroundColor = MagickColors.White;
        image.Alpha(AlphaAction.Remove);
        image.Depth = 8;
        image.Quality = (uint)quality;
    }
}

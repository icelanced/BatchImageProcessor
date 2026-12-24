using System.Diagnostics;
using BatchImageProcessor.Core.Interfaces;
using BatchImageProcessor.Core.Models;
using ImageMagick;

namespace BatchImageProcessor.Core.Services;

public sealed class MagickImageProcessor : IImageProcessor
{
    public ProcessingResult Process(
        string inputPath, string outputPath, ProcessingOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        cancellationToken.ThrowIfCancellationRequested();

        inputPath = Path.GetFullPath(inputPath);
        outputPath = Path.GetFullPath(outputPath);
        var inputFormat = ResolveFormat(inputPath);
        var format = ResolveFormat(outputPath);
        if (File.Exists(outputPath))
            throw new IOException("Выходной файл уже существует. Выберите другое имя.");

        var stopwatch = Stopwatch.StartNew();
        var original = new FileInfo(inputPath);
        long originalBytes = original.Length;
        DateTime created = original.CreationTimeUtc;
        DateTime modified = original.LastWriteTimeUtc;
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        string temporaryPath = Path.Combine(Path.GetDirectoryName(outputPath)!,
            $".{Guid.NewGuid():N}.tmp");

        try
        {
            using var input = File.OpenRead(inputPath);
            using var images = new MagickImageCollection(input, new MagickReadSettings { Format = inputFormat });
            if (images.Count == 0)
                throw new InvalidDataException("Изображение не содержит страниц.");
            if (images.Count > 1 && format != MagickFormat.Tiff)
                throw new NotSupportedException("Для многостраничного изображения выберите TIFF.");

            foreach (var image in images)
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var operation in options.Operations)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    operation.Execute(image);
                }

                image.Format = format;
                if (format == MagickFormat.Tiff)
                    ConfigureTiff(image, options.TiffCompression);
                else if (format == MagickFormat.Jpeg)
                    ConfigureJpeg(image, options.JpegQuality);
            }

            // TIFF-кодек перечитывает таблицы страниц при записи многостраничного файла.
            cancellationToken.ThrowIfCancellationRequested();
            using (var output = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.ReadWrite))
                images.Write(output, format);

            cancellationToken.ThrowIfCancellationRequested();
            long outputBytes = new FileInfo(temporaryPath).Length;
            if (options.PreserveDates)
            {
                File.SetCreationTimeUtc(temporaryPath, created);
                File.SetLastWriteTimeUtc(temporaryPath, modified);
            }

            // Переименование в той же папке публикует только готовый файл.
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, outputPath, overwrite: false);
            return new ProcessingResult(inputPath, outputPath, originalBytes,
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

    private static void ConfigureTiff(IMagickImage<ushort> image, TiffCompressionOptions options)
    {
        image.Settings.Compression = options.Method switch
        {
            TiffCompression.None => CompressionMethod.NoCompression,
            TiffCompression.Lzw => CompressionMethod.LZW,
            TiffCompression.Deflate => CompressionMethod.Zip,
            TiffCompression.Jpeg => CompressionMethod.JPEG,
            TiffCompression.Rle => CompressionMethod.RLE,
            _ => throw new ArgumentOutOfRangeException(nameof(options))
        };

        // TIFF-кодек ImageMagick использует десятки Quality как уровень Deflate.
        if (options.Method == TiffCompression.Deflate)
            image.Quality = (uint)(options.DeflateLevel * 10);
        if (options.Method == TiffCompression.Jpeg)
            ConfigureJpeg(image, options.JpegQuality);
    }

    private static void ConfigureJpeg(IMagickImage<ushort> image, int quality)
    {
        image.BackgroundColor = MagickColors.White;
        image.Alpha(AlphaAction.Remove);
        image.Depth = 8;
        image.Quality = (uint)quality;
    }
}

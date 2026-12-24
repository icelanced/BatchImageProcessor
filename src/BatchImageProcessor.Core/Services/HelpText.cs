namespace BatchImageProcessor.Core.Services;

public static class HelpText
{
    public const string Cli = """
        batchimage process --input ./photos --output ./result --format tiff --compression Deflate --level 9 --threads 4
        batchimage process --input a.png b.jpg --output ./result --format jpg --quality 85 --width 1920 --height 1080
        batchimage process --session session.json --report result.csv

        Параметры:
          --input <файлы или папки>  --recursive
          --output <папка>  --format original|tiff|jpg|png|bmp|webp
          --compression None|Lzw|Deflate|Jpeg|Rle
          --level 1–9  --quality 1–100  --threads 1–64  --preserve-dates
          --width <px> --height <px> --exact-size --rotate <градусы>
          --crop-x <px> --crop-y <px> --crop-width <px> --crop-height <px>
          --flip-horizontal --flip-vertical --grayscale
          --session <json> --report <csv> --save-session <json> --help
        """;
}

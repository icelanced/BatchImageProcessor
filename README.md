# BatchImageProcessor — пакетная обработка изображений

Учебный проект темы №10. Автор: Максим Ночной. C# / .NET 10, WPF, MVVM (привязка данных к ViewModel), Magick.NET Q16, System.CommandLine, NUnit.

## Запуск

На Windows x64 с установленным .NET 10 Desktop Runtime откройте `release/BatchImageProcessor.Gui.exe`. Консольная версия — `release/BatchImageProcessor.Cli.exe`.

Для разработки откройте `BatchImageProcessor.slnx` в Visual Studio 2026 или VS Code с .NET 10 SDK.

```powershell
dotnet restore
dotnet build
dotnet test
dotnet run --project src/BatchImageProcessor.Gui
```

### Создание готовой сборки

Выполните из корня репозитория после установки .NET 10 SDK. Готовые программы будут в папке `release`.

```powershell
dotnet publish src/BatchImageProcessor.Gui -c Release -r win-x64 --self-contained false -o ./release
dotnet publish src/BatchImageProcessor.Cli -c Release -r win-x64 --self-contained false -o ./release
```

## Архитектура

- Core — модели, классы операций, интерфейсы, обработка TIFF, планирование пакета, многопоточность и статистика, JSON и CSV.
- GUI — графический интерфейс WPF с ViewModel и ObservableCollection, подписка на события Core с обновлением через Dispatcher.
- CLI — командный интерфейс через System.CommandLine, использующий те же модели, BatchProcessor и SessionStore.
- Tests — NUnit-тесты и интеграционные сценарии с реальными изображениями.

Основные файлы Core сгруппированы по назначению:

| Файл | Что объяснять на защите |
|---|---|
| `Models/BatchSession.cs` | Состояние GUI/CLI и создание операций из параметров пользователя |
| `Models/ProcessingOptions.cs` | Единый набор параметров обработки одного файла, включая TIFF |
| `Operations/ImageOperations.cs` | Интерфейс реализуется через общий базовый класс, каждая операция имеет собственный `Execute` |
| `Services/BatchFilePlanner.cs` | Поиск исходных изображений и выбор свободных выходных имён |
| `Services/MagickImageProcessor.cs` | Загрузка, применение операций, сжатие, сохранение и измерение размера одного файла |
| `Services/BatchProcessor.cs` | Параллельное выполнение заданий, отмена, обработка ошибок и отправка событий |
| `Events/ProcessingEvents.cs` | Данные событий прогресса, результата и журнала |
| `Models/ProcessingResults.cs` | Результат отдельного файла и итоговая статистика пакета |
| `Services/SessionStore.cs` | Сохранение и восстановление параметров в JSON |

```mermaid
graph TD
    GUI --> Core
    CLI --> Core
    Tests --> Core
    Core --> MagickNET
    Core --> JSON
```

## Управление

Добавьте файлы или папку, либо перетащите их в окно. Выберите выходную папку, формат (`original`, TIFF, JPEG, PNG, BMP, WebP) и параметры. Доступны обрезка, изменение размера, вращение, отражение и оттенки серого. Размеры 0 × 0 отключают изменение размера и обрезку.

В тёмном интерфейсе параметры организованы в четыре раздела: сжатие TIFF, конвертация, размер, поворот и эффекты. Параметры можно сочетать между разделами; кнопка «Сбросить» возвращает настройки обработки к исходным. Уровень Deflate и качество JPEG задаются ползунками с допустимыми значениями. Настройки обрезки и многопоточности находятся в раскрываемом разделе «Дополнительные параметры».

TIFF поддерживает None, LZW, Deflate (уровни 1–9), JPEG (качество 1–100) и RLE. Многостраничные TIFF сохраняют все страницы; для них выбирайте TIFF на выходе. JPEG-сжатие преобразует изображение к 8 битам на канал и удаляет прозрачность на белом фоне.

Во время работы отображаются индивидуальные результаты, общий прогресс, журнал, количество успешно обработанных, ошибочных и отменённых файлов. Под таблицей показаны исходный и выходной объёмы, коэффициент, экономия и время обработки. Кнопка «Отчёт CSV» сохраняет подробный отчёт.

| Клавиши | Действие |
|---|---|
| F1 | Справка GUI и CLI |
| Ctrl+O / Ctrl+D | Добавить файлы / папку |
| Ctrl+S / Ctrl+L | Сохранить / загрузить сеанс JSON |
| Ctrl+Enter | Начать обработку |
| Esc | Отменить |
| Delete | Удалить выбранные файлы из списка |

При закрытии сохраняются список и параметры в `%LOCALAPPDATA%/BatchImageProcessor/settings.json`. Отдельный JSON-сеанс можно открыть в GUI или CLI. Восстановление сеанса восстанавливает очередь и параметры для запуска обработки.

## Командная строка

```powershell
./release/BatchImageProcessor.Cli.exe process --help
./release/BatchImageProcessor.Cli.exe process --input ./samples --output ./demo-results/lzw --format tiff --compression Lzw --threads 4 --preserve-dates --report ./lzw.csv
./release/BatchImageProcessor.Cli.exe process --input ./samples --output ./demo-results/deflate --format tiff --compression Deflate --level 9 --threads 2 --save-session ./demo.json --report ./deflate.csv
./release/BatchImageProcessor.Cli.exe process --session ./demo.json
./release/BatchImageProcessor.Cli.exe process --input ./samples --output ./demo-results/jpg --format jpg --quality 80 --width 640 --height 480 --rotate 90
```

Выберите `--recursive` для вложенных папок. Ctrl+C запускает кооперативную отмену. Коды завершения: 0 — успех, 1 — ошибки, 130 — отмена. Существующие выходные файлы не перезаписываются: планировщик подбирает свободные имена. Не комбинируйте `--session` с параметрами обработки; разрешены `--report` и `--save-session`.

Для обработки одного файла используется та же команда `process`, например `process --input photo.png --output ./result --format tiff --compression Lzw`.

Другие параметры: `--crop-x`, `--crop-y`, `--crop-width`, `--crop-height`, `--exact-size`, `--flip-horizontal`, `--flip-vertical`, `--grayscale`.

## Многопоточность, ООП и статистика

IImageOperation и абстрактный ImageOperationBase задают контракт операций. IImageProcessor реализован MagickImageProcessor. BatchProcessor использует Parallel.ForEachAsync с ограничением количества задач и событиями ProgressChanged, FileProcessed, LogReceived. CancellationToken останавливает запуск новых задач и позволяет текущим операциям завершиться на безопасной границе. Частично созданные файлы удаляются.

Краткое объяснение алгоритма для защиты:

1. GUI или CLI формирует `BatchSession`. Из неё получаем список входных и выходных путей и `ProcessingOptions` с коллекцией операций.
2. `BatchProcessor` передаёт независимые задания в `Parallel.ForEachAsync`. Лимит потоков задаётся параметром пользователя.
3. `MagickImageProcessor` открывает файл через Magick.NET и последовательно вызывает `Execute` у каждой операции. Затем выбирает формат и метод сжатия, записывает временный файл, переносит даты и публикует результат.
4. `BatchProcessor` собирает результаты. Через события интерфейс получает прогресс и сообщения, а `BatchStatistics` считает общий объём, экономию и время. Один ошибочный файл отражается в журнале, остальные продолжают обрабатываться.

Полиморфизм виден в цикле `foreach (var operation in options.Operations)`: обработчик вызывает один метод `Execute`, а конкретный класс выполняет изменение размера, вращение, обрезку или другую операцию.

Результаты сохраняются в первоначальном порядке заданий. Общая экономия = (1 − сумма размеров результатов / сумма исходных размеров) × 100%; коэффициент = сумма исходных размеров / сумма размеров результатов. Суммы учитывают только успешные файлы. Отрицательная экономия означает увеличение файла. Общее время измеряется одним Stopwatch.

## Сценарий защиты

1. Добавьте изображения из samples и обработайте в TIFF/LZW с сохранением дат.
2. Запустите тот же набор с Deflate 1 и 9, сравните размеры и время в таблице.
3. Продемонстрируйте изменение размеров и вращение, сохраните сеанс.
4. Выполните сеанс из CLI и откройте CSV.
5. Покажите работу кнопки отмены на большом наборе, F1 и автоматические тесты.

Собственные демонстрационные изображения в samples сгенерированы программно. Блокнот demo.ipynb сравнивает пять режимов TIFF-сжатия через CLI. Все проверки запускаются командой dotnet test.

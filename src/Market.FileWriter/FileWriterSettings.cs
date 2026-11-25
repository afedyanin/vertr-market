namespace Market.FileWriter;

/// <summary>
/// Настройки записи потока стаканов в файлы.
/// </summary>
public class FileWriterSettings
{
    public const string SectionName = nameof(FileWriterSettings);

    /// <summary>
    /// Каталог для файлов <c>books_YYYY-MM-DD.bin.gz</c>. Относительный путь
    /// считается от рабочего каталога приложения. В Docker сюда монтируется
    /// каталог хоста.
    /// </summary>
    public string OutputDirectory { get; set; } = "books";
}

var report = new Report("Factory Method", "csv, json, ....");
hi bahare
string format = "CSV";

var services = new Dictionary<string, ExportService>
{
    ["CSV"] = new CsvExportService(),
    ["JSON"] = new JsonExportService()
};

if (!services.TryGetValue(format, out var service))
    throw new NotSupportedException();

service.Export(report);

public record Report(string Title, string Content);

public abstract class ExportService()
{
    protected abstract IExporter CreateExporter();

    public void Export(Report report)
    {
        if (string.IsNullOrWhiteSpace(report.Content))
            throw new ArgumentException("Report content is empty.");

        Console.WriteLine("Starting export...");

        try
        {
            var exporter = CreateExporter();

            exporter.Export(report);
        }
        finally
        {
            Console.WriteLine("Export finished.");
        }
    }
}

public sealed class CsvExportService : ExportService
{
    protected override IExporter CreateExporter()
    {
        return new CsvExporter();
    }
}

public class JsonExportService : ExportService
{
    protected override IExporter CreateExporter()
    {
        return new JsonExporter();
    }
}

public interface IExporter
{
    void Export(Report report);
}

public class JsonExporter : IExporter
{
    public void Export(Report report)
    {
        Console.WriteLine($"Exporting JSON: {report.Content}");
    }
}

public class CsvExporter : IExporter
{
    public void Export(Report report)
    {
        Console.WriteLine($"Exporting CSV: {report.Content}");
    }
}

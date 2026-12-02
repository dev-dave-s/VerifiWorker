namespace VerifiWorker.Models;

public class PlantConfig
{
    public string Name { get; set; } = null!;
    public PlantArcherOptions Archer { get; set; } = null!;
    public PlantVerifiOptions Verifi { get; set; } = null!;
    public PlantProcessorOptions Processor { get; set; } = null!;
}

public class PlantArcherOptions
{
    public string ConnectionString { get; set; } = null!;
}

public class PlantVerifiOptions
{
    public string Login { get; set; } = null!;
    public string Password { get; set; } = null!;
    public bool IsTestingMode { get; set; }
}

public class PlantProcessorOptions
{
    public bool MultiLane { get; set; }
    public bool IsMetric { get; set; }
    public bool IsRegionalPrefix { get; set; }
}
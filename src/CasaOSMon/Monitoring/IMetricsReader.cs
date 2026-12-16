namespace CasaOSMon.Monitoring;

public interface IMetricsReader
{
    SystemSnapshot Read();
}

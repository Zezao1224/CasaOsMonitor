using CasaOSMon.Monitoring.Docker;
using Microsoft.Extensions.Options;

namespace CasaOSMon.Monitoring;

/// <summary>
/// Singleton com as últimas leituras e um histórico curto em memória.
/// Os componentes assinam <see cref="Changed"/> para redesenhar a tela.
/// </summary>
public sealed class MetricsStore(IOptions<MonitorOptions> options)
{
    private readonly int _capacity = Math.Max(10, options.Value.HistorySize);
    private readonly Queue<SystemSnapshot> _history = new();
    private readonly Queue<NasSnapshot> _nasHistory = new();
    private readonly Lock _lock = new();

    public int Capacity => _capacity;

    public SystemSnapshot? Latest { get; private set; }
    public NasSnapshot? LatestNas { get; private set; }

    /// <summary>Só a última leitura: a lista já é o resumo, sem histórico.</summary>
    public ContainersSnapshot? Containers { get; private set; }

    public event Action? Changed;

    public IReadOnlyList<SystemSnapshot> GetHistory()
    {
        lock (_lock) return _history.ToArray();
    }

    public IReadOnlyList<NasSnapshot> GetNasHistory()
    {
        lock (_lock) return _nasHistory.ToArray();
    }

    public void Add(SystemSnapshot snapshot)
    {
        lock (_lock)
        {
            Push(_history, snapshot);
            Latest = snapshot;
        }
        Changed?.Invoke();
    }

    public void AddNas(NasSnapshot snapshot)
    {
        lock (_lock)
        {
            Push(_nasHistory, snapshot);
            LatestNas = snapshot;
        }
        Changed?.Invoke();
    }

    public void SetContainers(ContainersSnapshot snapshot)
    {
        Containers = snapshot;
        Changed?.Invoke();
    }

    private void Push<T>(Queue<T> queue, T item)
    {
        queue.Enqueue(item);
        while (queue.Count > _capacity) queue.Dequeue();
    }
}

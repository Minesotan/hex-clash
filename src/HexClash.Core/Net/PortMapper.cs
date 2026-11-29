using System.Diagnostics;
using Mono.Nat;

namespace HexClash.Net;

/// <summary>
/// Asks the home router (via UPnP / NAT-PMP) to forward the game's UDP port to this PC,
/// so friends can join over the internet without manual port forwarding.
/// Many routers support this; when one doesn't, the host must forward the port by hand.
/// </summary>
public sealed class PortMapper : IDisposable
{
    public enum MapState { Searching, Mapped, Unavailable }

    private static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(8);

    private readonly int _port;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly object _gate = new();
    private INatDevice? _device;
    private Mapping? _mapping;
    private volatile MapState _state = MapState.Searching;
    private volatile string? _externalIp;
    private bool _disposed;

    public PortMapper(int port)
    {
        _port = port;
        NatUtility.DeviceFound += OnDeviceFound;
        NatUtility.StartDiscovery();
    }

    public MapState State =>
        _state == MapState.Searching && _clock.Elapsed > SearchTimeout ? MapState.Unavailable : _state;

    /// <summary>The router's public IP address, once the mapping succeeded.</summary>
    public string? ExternalIp => _externalIp;

    private async void OnDeviceFound(object? sender, DeviceEventArgs e)
    {
        lock (_gate)
        {
            if (_disposed || _device != null) return;
            _device = e.Device;
        }

        try
        {
            Mapping mapping;
            try
            {
                mapping = new Mapping(Mono.Nat.Protocol.Udp, _port, _port, 7200, "Hex Clash");
                await e.Device.CreatePortMapAsync(mapping);
            }
            catch (MappingException)
            {
                // Some routers only accept permanent (lifetime 0) mappings.
                mapping = new Mapping(Mono.Nat.Protocol.Udp, _port, _port, 0, "Hex Clash");
                await e.Device.CreatePortMapAsync(mapping);
            }

            _mapping = mapping;
            _externalIp = (await e.Device.GetExternalIPAsync()).ToString();
            _state = MapState.Mapped;
        }
        catch
        {
            _state = MapState.Unavailable;
        }
        finally
        {
            if (_disposed) RemoveMapping();
        }
    }

    private void RemoveMapping()
    {
        var device = _device;
        var mapping = _mapping;
        _mapping = null;
        if (device == null || mapping == null) return;
        try
        {
            device.DeletePortMapAsync(mapping).Wait(TimeSpan.FromSeconds(1));
        }
        catch
        {
            // Best effort; the mapping expires on its own.
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        NatUtility.DeviceFound -= OnDeviceFound;
        try { NatUtility.StopDiscovery(); } catch { /* ignore */ }
        RemoveMapping();
    }
}

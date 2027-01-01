using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class MaritimeTrade
{
    private readonly FreightManifest _manifest;
    internal readonly List<(CargoOrder Order, double Quantity, double Value)> ReliefArrivals = [];

    internal FreightManifest.Balance Transit(string traffic, string buyer) => _manifest.For(traffic, buyer);

    private static FreightCourse.Point Point(Port port) => new(port.Site.Longitude, port.Site.Latitude);

    private double Dispatch(CargoOrder order, double price, Port a, Port b, SeaPassages.Booking booking,
        bool rerouted, double duration, FreightManifest.ReliefDelivery? relief)
    {
        var queue = a.Capacity > 0 ? 2 * Math.Pow(a.Used / a.Capacity, 3) : 0;
        var (share, sailed) = _manifest.Outstanding(order.Traffic, duration, queue);
        if (share > 0)
        {
            var value = booking.Slots * 10 * share;
            if (order.Traffic == "food") b.DeferredFood += value / price;
            _manifest.Keep(new(order, _month, a.Site.Id, b.Site.Id, booking.Via, value / price, value,
                duration, sailed, 0, rerouted)
            { SmallHullShare = booking.SmallHullShare }, relief);
        }
        var landed = booking.Slots * (1 - share);
        if (order.Traffic == "food")
        {
            a.CurrentFood += booking.Slots * 10 / price;
            var unload = Math.Min(landed, b.FreeFood * price / 10);
            if (landed - unload > 1e-12)
            {
                // Yesterday's arrivals can occupy the quay without consuming
                // the next shipping window. The excess waits, already paid.
                var value = (landed - unload) * 10;
                b.DeferredFood += value / price;
                b.Waiting += landed - unload;
                var wait = Math.Max(0, _manifest.Days - duration - queue) * .5;
                _manifest.Keep(new(order, _month, a.Site.Id, b.Site.Id, booking.Via, value / price, value,
                    duration, duration, wait, rerouted, booking.Via.Length), relief);
                landed = unload;
            }
            b.CurrentFood += landed * 10 / price;
        }
        b.Used += landed;
        return landed * 10;
    }

    private void Resume(CargoBatch batch)
    {
        _manifest.Open(batch);
        if (!_ports.TryGetValue(batch.To, out var port))
        {
            _manifest.Keep(batch with { WaitDays = batch.WaitDays + _manifest.Days });
            return;
        }
        var time = _manifest.Days;
        if (batch.Sailed < batch.Days && _passages.Affected(batch) && _ports.TryGetValue(batch.From, out var origin))
        {
            var (position, passed) = FreightCourse.Locate(Point(origin), Point(port), batch);
            var (at, blocked) = _passages.Locate(origin.Area, batch.Via, passed, batch.Order);
            if (blocked)
            {
                var left = batch.ValueUsd / 10;
                var trip = new SeaPassages.Voyage(position, Point(port), batch.Order.Traffic,
                    batch.Quantity > 0 ? batch.ValueUsd / batch.Quantity : 0, Point(origin), batch.SmallHullShare);
                var light = batch.SmallHullShare * left;
                foreach (var route in _passages.Book(at, port.Area, left, trip, batch.Order.Seller, batch.Order.Buyer))
                {
                    var share = route.Slots * 10 / batch.ValueUsd;
                    left -= route.Slots;
                    light -= route.Slots * (route.SmallHullShare ?? 0);
                    var changed = batch with
                    {
                        Quantity = batch.Quantity * share,
                        ValueUsd = route.Slots * 10,
                        Passed = passed,
                        SmallHullShare = route.SmallHullShare,
                        Turn = new(position.Longitude, position.Latitude, passed, batch.Sailed),
                        Via = [.. batch.Via.Take(passed), .. route.Via],
                        // A ship already under way does not load a second time.
                        Days = batch.Sailed + route.Days - 1,
                        Rerouted = true
                    };
                    _shipments.Add(new(batch.Order.Traffic, batch.From, batch.To, 0, 0, changed.Via, changed.Days,
                        route.Fees, true, 0, route.Insurance)
                    {
                        BookedTonnes = route.Tonnes,
                        DivertedUsd = changed.ValueUsd,
                        RebookedFrom = passed,
                        Seller = batch.Order.Seller != origin.Owner ? batch.Order.Seller : null,
                        Buyer = batch.Order.Buyer != port.Owner ? batch.Order.Buyer : null
                    });
                    Unload(changed, port, time);
                }
                if (left > 1e-12)
                    _manifest.Keep(batch with
                    {
                        Passed = passed,
                        SmallHullShare = light.HasValue ? Math.Clamp(light.Value / left, 0, 1) : null,
                        Quantity = batch.Quantity * (left * 10 / batch.ValueUsd),
                        ValueUsd = left * 10,
                        WaitDays = batch.WaitDays + time
                    });
                return;
            }
        }
        Unload(batch, port, time);
    }

    private void Unload(CargoBatch batch, Port port, double time)
    {
        var remaining = Math.Max(0, batch.Days - batch.Sailed);
        if (time < remaining)
        {
            _manifest.Keep(batch with { Sailed = batch.Sailed + time, WaitDays = 0 });
            return;
        }
        var pending = batch.ValueUsd / 10;
        var local = Available(port);
        if (local > 0) Receive(port, Math.Min(local, pending), 0);

        // A different berth in the same customs area and sea basin needs
        // coastal transport. Do not divert between foreign transit gateways.
        var spareTime = time - remaining;
        if (pending > 1e-12 && spareTime >= 2 && !port.Site.Caspian &&
            _byOwner.TryGetValue(port.Owner, out var alternatives))
        {
            foreach (var other in alternatives)
            {
                if (port == other || other.Area != port.Area) continue;
                var free = Available(other);
                if (free <= 0) continue;
                var days = FreightCourse.Days(Point(port), Point(other), 2, null, batch.Order.Traffic);
                if (days > spareTime) continue;
                Receive(other, Math.Min(pending, free), days);
                if (pending <= 1e-12) break;
            }
        }
        if (pending > 1e-12)
        {
            port.Waiting += pending;
            _manifest.Keep(batch with
            {
                Sailed = batch.Days,
                Quantity = batch.Quantity * (pending * 10 / batch.ValueUsd),
                ValueUsd = pending * 10,
                WaitDays = (remaining == 0 ? batch.WaitDays : 0) + spareTime,
                Passed = batch.Via.Length
            });
        }

        double Available(Port site)
        {
            if (_belligerents.Contains((site.Owner, batch.Order.Buyer))) return 0;
            var free = Math.Max(0, site.Capacity - site.Used);
            if (batch.Order.Traffic != "food") return free;
            var food = site.FreeFood;
            return Math.Min(free, food * batch.ValueUsd / (batch.Quantity * 10));
        }

        void Receive(Port site, double slots, double extraDays)
        {
            if (batch.Order.Traffic == "food")
                site.ReceivedFood += batch.Quantity * (slots * 10 / batch.ValueUsd);
            if (batch.Order.Relief)
                ReliefArrivals.Add((batch.Order, batch.Quantity * (slots * 10 / batch.ValueUsd), slots * 10));
            site.Used += slots;
            pending -= slots;
            _shipments.Add(new(batch.Order.Traffic, batch.From, site.Site.Id, 0, 0, batch.Via,
                batch.Days + extraDays, 0, batch.Rerouted || extraDays > 0, 0)
            {
                ArrivedUsd = slots * 10,
                DivertedUsd = extraDays > 0 ? slots * 10 : 0,
                Seller = batch.Order.Seller != _ports.GetValueOrDefault(batch.From)?.Owner ? batch.Order.Seller : null,
                Buyer = batch.Order.Buyer != site.Owner ? batch.Order.Buyer : null
            });
        }
    }
}

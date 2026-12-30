using System.Globalization;

namespace OpsPilot.DemoTelemetry;

internal sealed class TrafficEngine
{
    private const int RequestsPerSecond = 4;
    private const int Workers = 2;
    private const int MemoryLimitMiB = 512;
    private const int BacklogWarningAt = 15;
    private const double PressureWarningAt = 0.55;

    private static readonly TimeSpan ArrivalInterval = TimeSpan.FromSeconds(1.0 / RequestsPerSecond);
    private static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaximumCatchUp = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ErrorLineInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Hop = TimeSpan.FromMilliseconds(1);

    private readonly int _seed;
    private readonly PriorityQueue<Action, (long Ticks, long Sequence)> _due = new();
    private readonly Queue<(DateTimeOffset At, string TraceId)> _jobs = new();
    private readonly Dictionary<(string Service, string Code), (DateTimeOffset At, int Skipped)> _errorLines = [];
    private readonly Random _background;
    private List<TrafficEvent> _events = [];
    private ActiveIncident? _incident;
    private DateTimeOffset? _nextArrival;
    private DateTimeOffset _nextSample;
    private DateTimeOffset _nextDisconnect;
    private long _requestIndex;
    private long _sequence;
    private int _busyWorkers;
    private int _inventoryInProgress;

    public TrafficEngine(int seed)
    {
        this._seed = seed;
        this._background = new Random(seed);
    }

    public IReadOnlyList<TrafficEvent> Advance(DateTimeOffset now, ActiveIncident? incident)
    {
        this._incident = incident;
        this._events = [];
        if (this._nextArrival is null)
        {
            this._nextArrival = now;
            this._nextSample = now;
            this._nextDisconnect = now.AddSeconds(20);
        }

        // After a pause of the host, the missed traffic is left out instead of being sent in one burst.
        if (now - this._nextArrival.Value > MaximumCatchUp)
        {
            this._nextArrival = now;
            this._nextSample = now;
        }

        while (true)
        {
            DateTimeOffset arrival = this._nextArrival.Value;
            DateTimeOffset next = arrival < this._nextSample ? arrival : this._nextSample;
            if (this._due.TryPeek(out _, out (long Ticks, long Sequence) first) && first.Ticks <= next.UtcTicks)
            {
                if (first.Ticks > now.UtcTicks)
                {
                    break;
                }

                this._due.Dequeue()();
            }
            else if (next > now)
            {
                break;
            }
            else if (arrival <= this._nextSample)
            {
                this.Arrive(arrival);
                this._nextArrival = arrival + ArrivalInterval;
            }
            else
            {
                this.Sample(this._nextSample);
                this._nextSample += SampleInterval;
            }
        }

        return this._events;
    }

    private bool IsActive(string incidentId, DateTimeOffset at) =>
        this._incident is { } incident
        && incident.Id == incidentId
        && at >= incident.StartedAt
        && at < incident.EndsAt;

    private double Progress(DateTimeOffset at, double shareOfBuildup)
    {
        ActiveIncident incident = this._incident!;

        return Math.Min(1, (at - incident.StartedAt) / (incident.Buildup * shareOfBuildup));
    }

    private double Load(DateTimeOffset at) =>
        this.IsActive(Catalogue.ResourceSaturation, at) ? 0.15 + (0.82 * this.Progress(at, 0.5)) : 0.15;

    private void Arrive(DateTimeOffset slot)
    {
        long index = this._requestIndex++;
        var random = new Random(unchecked((this._seed * 1_000_003) + (int)index));
        DateTimeOffset start = slot + TimeSpan.FromMilliseconds(random.Next(100));
        var trace = new Trace(random, Id(random, 16));
        int kind = random.Next(100);
        bool disconnects = false;
        if (start >= this._nextDisconnect && kind >= 35)
        {
            disconnects = true;
            this._nextDisconnect = start.AddSeconds(this._background.Next(45, 90));
        }

        switch (kind)
        {
            case < 35:
                this.CreateOrder(trace, start);
                break;
            case < 70:
                this.GetOrder(trace, start, disconnects);
                break;
            case < 90:
                this.GetConfirmation(trace, start, disconnects);
                break;
            default:
                this.GetProduct(trace, start, disconnects);
                break;
        }
    }

    private void CreateOrder(Trace trace, DateTimeOffset start)
    {
        Reply reply = this.Serve(trace, Catalogue.GatewayCreateOrder, start, at =>
        {
            Reply orders = this.Call(trace, Catalogue.Gateway, Catalogue.CreateOrder, at, x => this.PlaceOrder(trace, x));

            return this.Forward(trace, orders);
        });
        this.At(reply.End, () => this._events.Add(new OrderFinished(reply.End, reply.Status == 201)));
    }

    private Reply PlaceOrder(Trace trace, DateTimeOffset at)
    {
        (Reply? failed, at) = this.Authenticate(trace, at);
        if (failed is not null)
        {
            return failed;
        }

        at = this.Query(trace, Catalogue.Orders, at);
        if (this.IsActive(Catalogue.ServerErrors, at) && trace.Random.NextDouble() < 0.6)
        {
            return new Reply(500, at + Milliseconds(trace, 2, 6))
            {
                Fault = new Fault(
                    "ORDER_MAPPING_FAILED",
                    "Order creation failed: the order read from the database has no value in column 'currency'"
                )
                {
                    Exception = "System.InvalidOperationException: Nullable object must have a value. at OrderMapper.ToOrder",
                },
            };
        }

        Reply stock = this.Call(trace, Catalogue.Orders, Catalogue.ReserveStock, at, x => this.UseStock(trace, x, lookup: false));
        if (stock.Status >= 500)
        {
            return new Reply(stock.Status, stock.End + Hop) { Message = "Order failed: inventory-service did not reserve stock" };
        }

        Reply payment = this.Call(trace, Catalogue.Orders, Catalogue.ChargeCard, stock.End + Hop, x => this.Charge(trace, x));
        if (payment.Status >= 500)
        {
            return new Reply(502, payment.End + Hop) { Message = "Order failed: payment-service did not confirm the charge" };
        }

        DateTimeOffset saved = this.Query(trace, Catalogue.Orders, payment.End + Hop);
        DateTimeOffset end = saved + Milliseconds(trace, 3, 9);
        this.At(end, () => this.Enqueue(end, trace.TraceId));

        return new Reply(201, end) { Message = "Order created" };
    }

    private void GetOrder(Trace trace, DateTimeOffset start, bool disconnects) =>
        this.Serve(trace, Catalogue.GatewayGetOrder, start, at =>
        {
            Reply orders = this.Call(trace, Catalogue.Gateway, Catalogue.GetOrder, at, x =>
            {
                (Reply? failed, DateTimeOffset after) = this.Authenticate(trace, x);

                return failed ?? new Reply(
                    trace.Random.Next(200) == 0 ? 404 : 200,
                    this.Query(trace, Catalogue.Orders, after) + Milliseconds(trace, 2, 8)
                );
            });

            return Disconnect(disconnects, this.Forward(trace, orders));
        });

    private void GetConfirmation(Trace trace, DateTimeOffset start, bool disconnects) =>
        this.Serve(trace, Catalogue.GatewayGetConfirmation, start, at =>
        {
            Reply status = this.Call(trace, Catalogue.Gateway, Catalogue.GetConfirmation, at, x =>
            {
                DateTimeOffset after = this.Query(trace, Catalogue.Processor, x);
                if (!this.IsActive(Catalogue.QueueBacklog, x))
                {
                    return new Reply(200, after + Milliseconds(trace, 2, 8));
                }

                after += Milliseconds(trace, 1200, 3200) * this.Progress(x, 0.25);

                return new Reply(200, after)
                {
                    Message = $"Status lookup was slow with {this._jobs.Count} confirmations waiting",
                };
            });

            return Disconnect(disconnects, this.Forward(trace, status));
        });

    private void GetProduct(Trace trace, DateTimeOffset start, bool disconnects) =>
        this.Serve(trace, Catalogue.GatewayGetProduct, start, at =>
        {
            Reply product = this.Call(trace, Catalogue.Gateway, Catalogue.GetProduct, at, x => this.UseStock(trace, x, lookup: true));

            return Disconnect(disconnects, this.Forward(trace, product));
        });

    private static Reply Disconnect(bool disconnects, Reply reply) =>
        disconnects && reply.Status < 500
            ? reply with
            {
                Status = 499,
                Fault = new Fault("CLIENT_DISCONNECTED", "Response was not sent: the client closed the connection"),
            }
            : reply;

    private (Reply? Failed, DateTimeOffset At) Authenticate(Trace trace, DateTimeOffset at)
    {
        if (this.IsActive(Catalogue.DependencyFailure, at))
        {
            DateTimeOffset refused = at + Milliseconds(trace, 1, 4);
            this.Depend(Catalogue.Orders, Catalogue.Authentication, at, refused, failed: true);

            return (
                new Reply(503, refused + Hop)
                {
                    Fault = new Fault(
                        "AUTH_CONNECTION_REFUSED",
                        "Session check failed: connection to authentication-service:8080 was refused"
                    )
                    {
                        Exception = "System.Net.Sockets.SocketException: Connection refused",
                    },
                },
                refused
            );
        }

        Reply reply = this.Call(trace, Catalogue.Orders, Catalogue.VerifySession, at, x =>
            new Reply(200, x + Milliseconds(trace, 4, 18)) { Message = "Session verified" });

        return (null, reply.End + Hop);
    }

    private Reply UseStock(Trace trace, DateTimeOffset at, bool lookup)
    {
        if (this.IsActive(Catalogue.DatabaseTimeout, at))
        {
            if (trace.Random.NextDouble() < 0.6)
            {
                DateTimeOffset gaveUp = at + TimeSpan.FromSeconds(5) + Milliseconds(trace, 1, 30);
                this.Depend(Catalogue.Inventory, Catalogue.Database, at, gaveUp, failed: true);

                return new Reply(503, gaveUp + Hop)
                {
                    Fault = new Fault(
                        "DB_POOL_TIMEOUT",
                        "Timed out after 5000 ms waiting for a database connection: all 20 connections of the pool are in use"
                    )
                    {
                        Exception = "Npgsql.NpgsqlException: The connection pool has been exhausted",
                    },
                };
            }

            DateTimeOffset waited = at + Milliseconds(trace, 900, 3500);
            DateTimeOffset queried = this.Query(trace, Catalogue.Inventory, waited);

            return new Reply(200, queried + Hop) { Message = "Request completed after waiting for a database connection" };
        }

        if (this.IsActive(Catalogue.ResourceSaturation, at))
        {
            double progress = this.Progress(at, 0.5);
            if (this.Load(at) >= 0.8 && trace.Random.NextDouble() < 0.2)
            {
                return new Reply(503, at + TimeSpan.FromSeconds(5) + Milliseconds(trace, 1, 40))
                {
                    Fault = new Fault(
                        "WORKER_WAIT_TIMEOUT",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Request gave up after 5000 ms waiting for a worker thread; CPU is at {this.Load(at) * 100:0}% of the limit"
                        )
                    ),
                };
            }

            DateTimeOffset started = at + (Milliseconds(trace, 1800, 3800) * (progress * progress));

            return new Reply(200, this.Query(trace, Catalogue.Inventory, started) + Milliseconds(trace, 5, 20));
        }

        DateTimeOffset end = this.Query(trace, Catalogue.Inventory, at) + Milliseconds(trace, 3, 12);

        return new Reply(lookup && trace.Random.Next(100) == 0 ? 404 : 200, end);
    }

    private Reply Charge(Trace trace, DateTimeOffset at)
    {
        bool slow = this.IsActive(Catalogue.LatencySpike, at);
        bool timesOut = slow && trace.Random.NextDouble() < 0.06;
        TimeSpan call = timesOut
            ? TimeSpan.FromSeconds(5)
            : slow ? Milliseconds(trace, 2200, 4600) : Milliseconds(trace, 80, 230);
        DateTimeOffset answered = at + call;
        this.Depend(Catalogue.Payment, Catalogue.CardProvider, at, answered, timesOut);

        if (timesOut)
        {
            return new Reply(504, answered + Hop)
            {
                Fault = new Fault("CARD_PROVIDER_TIMEOUT", "Card provider did not answer within 5000 ms; the charge was abandoned")
                {
                    Exception = "System.TimeoutException: The request to card-provider timed out",
                },
            };
        }

        return new Reply(200, answered + Hop)
        {
            Fault = slow
                ? new Fault(
                    "CARD_PROVIDER_SLOW",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Card provider answered after {call.TotalMilliseconds:0} ms, above the 2000 ms limit"
                    )
                )
                : null,
            Message = "Card charged",
        };
    }

    private Reply Forward(Trace trace, Reply child)
    {
        DateTimeOffset end = child.End + Milliseconds(trace, 1, 5);

        return new Reply(child.Status, end)
        {
            Message = child.Status >= 500 ? $"Upstream {child.Service} returned {child.Status}" : null,
        };
    }

    private Reply Call(
        Trace trace,
        string caller,
        Endpoint endpoint,
        DateTimeOffset at,
        Func<DateTimeOffset, Reply> handle
    )
    {
        Reply reply = this.Serve(trace, endpoint, at + Hop, handle);
        DateTimeOffset returned = reply.End + Hop;
        this.Depend(caller, endpoint.Service, at, returned, reply.Status >= 500);

        return reply with { End = returned };
    }

    private Reply Serve(Trace trace, Endpoint endpoint, DateTimeOffset start, Func<DateTimeOffset, Reply> handle)
    {
        string spanId = Id(trace.Random, 8);
        this.At(start, () =>
        {
            this.CountInventory(endpoint, 1);
            this._events.Add(new RequestStarted(start, endpoint.Service));
        });
        Reply reply = handle(start + Milliseconds(trace, 1, 4)) with { Service = endpoint.Service };
        TimeSpan duration = reply.End - start;
        this.At(reply.End, () =>
        {
            this.CountInventory(endpoint, -1);
            this._events.Add(new RequestEnded(reply.End, endpoint, reply.Status, duration, trace.TraceId));
            var line = new LogLine(
                reply.End,
                endpoint.Service,
                reply.Status >= 500 ? "warn" : "info",
                reply.Message ?? "Request completed",
                endpoint.Operation
            )
            {
                Route = $"{endpoint.Method} {endpoint.Route}",
                Status = reply.Status,
                DurationMs = Math.Round(duration.TotalMilliseconds),
                TraceId = trace.TraceId,
                SpanId = spanId,
            };
            this.Write(line, reply.Fault);
        });

        return reply;
    }

    private void CountInventory(Endpoint endpoint, int change) =>
        this._inventoryInProgress += endpoint.Service == Catalogue.Inventory ? change : 0;

    private DateTimeOffset Query(Trace trace, string service, DateTimeOffset at)
    {
        DateTimeOffset end = at + Milliseconds(trace, 3, 14);
        this.Depend(service, Catalogue.Database, at, end, failed: false);

        return end + Hop;
    }

    private void Depend(string service, string dependency, DateTimeOffset start, DateTimeOffset end, bool failed) =>
        this.At(end, () => this._events.Add(new DependencyCalled(end, service, dependency, end - start, failed)));

    // A repeated failure is written as an error only now and then, so that error lines stay few enough to read.
    private void Write(LogLine line, Fault? fault)
    {
        if (fault is null)
        {
            this._events.Add(line);
            return;
        }

        (string, string) key = (line.Service, fault.Code);
        bool seen = this._errorLines.TryGetValue(key, out (DateTimeOffset At, int Skipped) last);
        bool admitted = !seen || line.Time - last.At >= ErrorLineInterval;
        this._errorLines[key] = admitted ? (line.Time, 0) : (last.At, last.Skipped + 1);
        this._events.Add(line with
        {
            Level = admitted ? "error" : "warn",
            Message = fault.Message,
            ErrorCode = fault.Code,
            Exception = fault.Exception,
            SimilarSinceLast = admitted && last.Skipped > 0 ? last.Skipped : null,
        });
    }

    private void Enqueue(DateTimeOffset at, string traceId)
    {
        this._jobs.Enqueue((at, traceId));
        this.StartJobs(at);
    }

    private void StartJobs(DateTimeOffset at)
    {
        while (this._busyWorkers < Workers && this._jobs.TryDequeue(out (DateTimeOffset At, string TraceId) job))
        {
            this._busyWorkers++;
            this.RunJob(at, job.TraceId);
        }
    }

    private void RunJob(DateTimeOffset start, string traceId)
    {
        var trace = new Trace(this._background, traceId);
        bool slow = this.IsActive(Catalogue.QueueBacklog, start);
        TimeSpan send = slow ? Milliseconds(trace, 6000, 9000) : Milliseconds(trace, 150, 450);
        DateTimeOffset sending = this.Query(trace, Catalogue.Processor, start);
        DateTimeOffset end = sending + send;
        this.Depend(Catalogue.Processor, Catalogue.MailProvider, sending, end, failed: false);
        DateTimeOffset late = sending + TimeSpan.FromSeconds(5);
        if (slow && this.IsActive(Catalogue.QueueBacklog, late))
        {
            this.At(late, () => this.Write(
                new LogLine(late, Catalogue.Processor, "warn", string.Empty, "SendConfirmation") { TraceId = trace.TraceId },
                new Fault("MAIL_PROVIDER_SLOW", "The mail provider has not answered after 5000 ms; the confirmation is still being sent")
            ));
        }

        this.At(end, () =>
        {
            this._events.Add(new JobEnded(end, end - start));
            this._events.Add(new LogLine(end, Catalogue.Processor, "info", "Confirmation sent", "SendConfirmation")
            {
                DurationMs = Math.Round((end - start).TotalMilliseconds),
                TraceId = trace.TraceId,
            });
            this._busyWorkers--;
            this.StartJobs(end);
        });
    }

    private void Sample(DateTimeOffset at)
    {
        this._events.Add(new PendingJobs(at, this._jobs.Count));

        double load = this.Load(at);
        double pressure = (load - 0.15) / 0.82;
        foreach (string service in Catalogue.Services)
        {
            if (service == Catalogue.Authentication && this.IsActive(Catalogue.DependencyFailure, at))
            {
                this._events.Add(new ResourcesSampled(at, service, 0, 0));
                continue;
            }

            bool saturated = service == Catalogue.Inventory && pressure > 0;
            double cpu = saturated ? load : 0.08 + (this._background.NextDouble() * 0.07);
            double memory = saturated ? 180 + (315 * pressure) : 150 + (this._background.NextDouble() * 20);
            this._events.Add(new ResourcesSampled(
                at,
                service,
                cpu * SampleInterval.TotalSeconds,
                (long)(memory * 1024 * 1024)
            ));
        }

        if (this.IsActive(Catalogue.ResourceSaturation, at) && load >= PressureWarningAt)
        {
            this.Write(
                new LogLine(at, Catalogue.Inventory, "warn", string.Empty, "ResourceCheck"),
                new Fault(
                    "RESOURCE_PRESSURE",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Close to the resource limits: CPU {load * 100:0}% of 1 core, memory {180 + (315 * pressure):0} of {MemoryLimitMiB} MiB, {this._inventoryInProgress} requests in progress"
                    )
                )
            );
        }

        if (this.IsActive(Catalogue.QueueBacklog, at) && this._jobs.Count >= BacklogWarningAt)
        {
            this.Write(
                new LogLine(at, Catalogue.Processor, "warn", string.Empty, "QueueCheck"),
                new Fault(
                    "QUEUE_BACKLOG",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Confirmation queue is falling behind: {this._jobs.Count} jobs pending, the oldest is {(at - this._jobs.Peek().At).TotalSeconds:0} s old"
                    )
                )
            );
        }
    }

    private void At(DateTimeOffset time, Action action) => this._due.Enqueue(action, (time.UtcTicks, this._sequence++));

    private static TimeSpan Milliseconds(Trace trace, int from, int to) =>
        TimeSpan.FromMilliseconds(from + (trace.Random.NextDouble() * (to - from)));

    private static string Id(Random random, int bytes)
    {
        byte[] id = new byte[bytes];
        random.NextBytes(id);

        return Convert.ToHexStringLower(id);
    }

    private sealed record Trace(Random Random, string TraceId);

    private sealed record Fault(string Code, string Message)
    {
        public string? Exception { get; init; }
    }

    private sealed record Reply(int Status, DateTimeOffset End)
    {
        public string Service { get; init; } = string.Empty;

        public string? Message { get; init; }

        public Fault? Fault { get; init; }
    }
}

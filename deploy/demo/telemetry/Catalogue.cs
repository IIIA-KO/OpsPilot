namespace OpsPilot.DemoTelemetry;

internal sealed record Incident(
    string Id,
    string Name,
    string Service,
    string Summary,
    string Symptoms,
    string WhatHappens,
    int DurationSeconds
);

internal sealed record Endpoint(string Service, string Method, string Route, string Operation);

internal static class Catalogue
{
    public const string Gateway = "api-gateway";
    public const string Orders = "orders-service";
    public const string Authentication = "authentication-service";
    public const string Inventory = "inventory-service";
    public const string Payment = "payment-service";
    public const string Processor = "order-processor";
    public const string Database = "database";
    public const string CardProvider = "card-provider";
    public const string MailProvider = "mail-provider";

    public const string LatencySpike = "latency-spike";
    public const string ServerErrors = "http-5xx-spike";
    public const string DatabaseTimeout = "database-timeout";
    public const string DependencyFailure = "dependency-failure";
    public const string QueueBacklog = "queue-backlog";
    public const string ResourceSaturation = "resource-saturation";

    public static readonly string[] Services = [Gateway, Orders, Authentication, Inventory, Payment, Processor];

    public static readonly Endpoint GatewayCreateOrder = new(Gateway, "POST", "/orders", "CreateOrder");
    public static readonly Endpoint GatewayGetOrder = new(Gateway, "GET", "/orders/{id}", "GetOrder");
    public static readonly Endpoint GatewayGetConfirmation =
        new(Gateway, "GET", "/orders/{id}/confirmation", "GetConfirmationStatus");
    public static readonly Endpoint GatewayGetProduct = new(Gateway, "GET", "/products/{id}", "GetProduct");
    public static readonly Endpoint CreateOrder = new(Orders, "POST", "/orders", "CreateOrder");
    public static readonly Endpoint GetOrder = new(Orders, "GET", "/orders/{id}", "GetOrder");
    public static readonly Endpoint VerifySession = new(Authentication, "POST", "/sessions/verify", "VerifySession");
    public static readonly Endpoint ReserveStock = new(Inventory, "POST", "/reservations", "ReserveStock");
    public static readonly Endpoint GetProduct = new(Inventory, "GET", "/products/{id}", "GetProduct");
    public static readonly Endpoint ChargeCard = new(Payment, "POST", "/charges", "ChargeCard");
    public static readonly Endpoint GetConfirmation =
        new(Processor, "GET", "/confirmations/{orderId}", "GetConfirmationStatus");

    public static readonly Endpoint[] Endpoints =
    [
        GatewayCreateOrder, GatewayGetOrder, GatewayGetConfirmation, GatewayGetProduct, CreateOrder, GetOrder,
        VerifySession, ReserveStock, GetProduct, ChargeCard, GetConfirmation,
    ];

    public static readonly (string Service, string Dependency)[] Dependencies =
    [
        (Gateway, Orders), (Gateway, Inventory), (Gateway, Processor),
        (Orders, Authentication), (Orders, Inventory), (Orders, Payment), (Orders, Database),
        (Inventory, Database), (Payment, CardProvider), (Processor, Database), (Processor, MailProvider),
    ];

    public static Incident[] Incidents(int durationSeconds) =>
    [
        new(
            LatencySpike,
            "Slow checkout",
            Payment,
            "Placing an order takes much longer than usual.",
            "Customers say that placing an order has become very slow. Most orders still go through, but a few end with an error.",
            "The external card provider that payment-service calls has become slow. Charges take several seconds and a few "
                + "time out after 5 seconds, so orders-service and api-gateway are slow too. A good analysis finds the slow "
                + "card provider behind payment-service, not a fault in orders-service or api-gateway.",
            durationSeconds
        ),
        new(
            ServerErrors,
            "Failing orders",
            Orders,
            "Many new orders end with a server error.",
            "Customers report that placing an order often fails with a server error. Browsing products still works.",
            "orders-service throws an exception on POST /orders after it reads an order whose currency value is missing, "
                + "and answers 500. Its dependencies are healthy and its other routes work. A good analysis names this "
                + "exception in orders-service.",
            durationSeconds
        ),
        new(
            DatabaseTimeout,
            "Orders time out",
            Inventory,
            "Orders fail after a long wait.",
            "Customers report that many orders fail after a long wait, and product pages are sometimes very slow or do not load.",
            "All database connections in the pool of inventory-service are in use. Requests wait 5 seconds for one and "
                + "give up, so orders-service and api-gateway answer 503. A good analysis finds the exhausted connection "
                + "pool of inventory-service.",
            durationSeconds
        ),
        new(
            DependencyFailure,
            "Orders unavailable",
            Authentication,
            "Viewing and placing orders stops working.",
            "Customers cannot view or place orders. The error appears immediately. Product pages still load.",
            "authentication-service refuses connections, so orders-service cannot check sessions and answers 503 at once. "
                + "authentication-service writes no logs and serves no requests. A good analysis says that it is "
                + "unreachable, without claiming why it stopped.",
            durationSeconds
        ),
        new(
            QueueBacklog,
            "Late confirmations",
            Processor,
            "Order confirmations arrive late.",
            "Customers say that order confirmations arrive very late or not at all, and checking the confirmation status is slow.",
            "The mail provider that order-processor calls has become slow, so each confirmation takes seconds to send. "
                + "Pending confirmations pile up and the status lookup slows down with them. A good analysis finds the slow "
                + "mail provider behind the growing queue.",
            durationSeconds
        ),
        new(
            ResourceSaturation,
            "Creeping slowness",
            Inventory,
            "The shop gets slower over a few minutes.",
            "Product pages and ordering have been getting slower over the last few minutes, and some requests fail.",
            "inventory-service is close to its CPU and memory limits. Requests wait for a worker thread, latency grows "
                + "gradually and some requests give up. A good analysis finds the resource pressure in inventory-service "
                + "and does not blame the database.",
            durationSeconds
        ),
    ];
}

using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProductsApi.Data;
using ProductsApi.Models;
using Tracelit.Metrics;

namespace ProductsApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ProductsController(
    AppDbContext db,
    TracelitMetrics metrics,
    ActivitySource tracer,
    ILogger<ProductsController> logger) : ControllerBase
{
    // GET /api/products
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        using var span = tracer.StartActivity("products.list", ActivityKind.Internal);
        span?.SetTag("operation", "list_all");

        logger.LogInformation("Listing all products");

        var products = await db.Products
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync();

        metrics.Counter("products.listed").Add(products.Count);
        span?.SetTag("products.count", products.Count);

        return Ok(products);
    }

    // GET /api/products/throw — explicit throw to test exception telemetry
    [HttpGet("throw")]
    public IActionResult Throw()
    {
        using var span = tracer.StartActivity("products.throw_simulation", ActivityKind.Internal);
        span?.SetTag("error.type", "InvalidOperationException");

        logger.LogError("Explicit throw simulation triggered");
        metrics.Counter("products.errors.throw").Add(1);

        throw new InvalidOperationException("Test exception from TracelitTestApp");
    }

    // GET /api/products/divide — integer divide-by-zero to test DivideByZeroException telemetry
    [HttpGet("divide")]
    public IActionResult Divide()
    {
        using var span = tracer.StartActivity("products.divide_simulation", ActivityKind.Internal);
        span?.SetTag("error.type", "DivideByZeroException");

        logger.LogError("Divide-by-zero simulation triggered");
        metrics.Counter("products.errors.divide").Add(1);

        int x = 1, y = 0;
        return Ok(x / y);
    }

    // GET /api/products/{id}
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        using var span = tracer.StartActivity("products.get", ActivityKind.Internal);
        span?.SetTag("product.id", id);

        logger.LogInformation("Fetching product {ProductId}", id);

        var product = await db.Products.FindAsync(id);

        if (product is null)
        {
            logger.LogWarning("Product {ProductId} not found", id);
            span?.SetTag("product.found", false);
            span?.SetStatus(ActivityStatusCode.Error, $"Product {id} not found");
            return NotFound(new { error = $"Product {id} not found" });
        }

        span?.SetTag("product.found", true);
        span?.SetTag("product.name", product.Name);
        return Ok(product);
    }

    // POST /api/products
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateProductRequest request)
    {
        using var span = tracer.StartActivity("products.create", ActivityKind.Internal);
        span?.SetTag("product.name", request.Name);
        span?.SetTag("product.price", (double)request.Price);

        logger.LogInformation("Creating product: {ProductName}", request.Name);

        var product = new Product
        {
            Name        = request.Name,
            Description = request.Description,
            Price       = request.Price,
            Stock       = request.Stock,
            CreatedAt   = DateTime.UtcNow,
            UpdatedAt   = DateTime.UtcNow,
        };

        db.Products.Add(product);
        await db.SaveChangesAsync();

        metrics.Counter("products.created").Add(1);
        metrics.Histogram("product.price").Record((double)request.Price);
        span?.SetTag("product.id", product.Id);

        logger.LogInformation("Product created with id {ProductId}", product.Id);

        return CreatedAtAction(nameof(GetById), new { id = product.Id }, product);
    }

    // PUT /api/products/{id}
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateProductRequest request)
    {
        using var span = tracer.StartActivity("products.update", ActivityKind.Internal);
        span?.SetTag("product.id", id);
        span?.SetTag("product.name", request.Name);

        logger.LogInformation("Updating product {ProductId}", id);

        var product = await db.Products.FindAsync(id);

        if (product is null)
        {
            logger.LogWarning("Update failed: product {ProductId} not found", id);
            span?.SetStatus(ActivityStatusCode.Error, $"Product {id} not found");
            return NotFound(new { error = $"Product {id} not found" });
        }

        product.Name        = request.Name;
        product.Description = request.Description;
        product.Price       = request.Price;
        product.Stock       = request.Stock;
        product.UpdatedAt   = DateTime.UtcNow;

        await db.SaveChangesAsync();

        metrics.Counter("products.updated").Add(1);
        logger.LogInformation("Product {ProductId} updated", id);

        return Ok(product);
    }

    // DELETE /api/products/{id}
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        using var span = tracer.StartActivity("products.delete", ActivityKind.Internal);
        span?.SetTag("product.id", id);

        logger.LogInformation("Deleting product {ProductId}", id);

        var product = await db.Products.FindAsync(id);

        if (product is null)
        {
            logger.LogWarning("Delete failed: product {ProductId} not found", id);
            span?.SetStatus(ActivityStatusCode.Error, $"Product {id} not found");
            return NotFound(new { error = $"Product {id} not found" });
        }

        db.Products.Remove(product);
        await db.SaveChangesAsync();

        metrics.Counter("products.deleted").Add(1);
        logger.LogInformation("Product {ProductId} deleted", id);

        return NoContent();
    }

    // GET /api/products/error — intentional 500 to generate error telemetry
    [HttpGet("error")]
    public IActionResult SimulateError()
    {
        using var span = tracer.StartActivity("products.error_simulation", ActivityKind.Internal);
        span?.SetTag("error.simulated", true);

        logger.LogError("Simulated error triggered by test endpoint");
        metrics.Counter("products.errors.simulated").Add(1);

        throw new InvalidOperationException("Simulated error for Tracelit error telemetry.");
    }

    // GET /api/products/crash — unhandled NullReferenceException
    [HttpGet("crash")]
    public IActionResult SimulateCrash()
    {
        using var span = tracer.StartActivity("products.crash_simulation", ActivityKind.Internal);
        span?.SetTag("error.type", "NullReferenceException");

        logger.LogCritical("Simulated crash — null dereference");
        metrics.Counter("products.crashes.simulated").Add(1);

        string? s = null;
        _ = s!.Length; // NullReferenceException
        return Ok();
    }

    // GET /api/products/slow — simulates a slow dependency (latency spike)
    [HttpGet("slow")]
    public async Task<IActionResult> SimulateSlow()
    {
        using var span = tracer.StartActivity("products.slow_request", ActivityKind.Internal);
        span?.SetTag("latency.simulated", true);

        logger.LogWarning("Slow request simulated — sleeping 3s");
        metrics.Counter("products.slow_requests").Add(1);

        await Task.Delay(3000);

        span?.SetStatus(ActivityStatusCode.Error, "Request exceeded latency threshold");
        return StatusCode(504, new { error = "Gateway timeout — simulated slow dependency." });
    }

    // GET /api/products/stacktrace — deep call chain to produce a rich stack trace
    [HttpGet("stacktrace")]
    public IActionResult SimulateStackTrace()
    {
        using var span = tracer.StartActivity("products.stacktrace_simulation", ActivityKind.Internal);
        span?.SetTag("error.type", "ArgumentException");

        logger.LogError("Deep stack trace simulation triggered");
        metrics.Counter("products.errors.stacktrace").Add(1);

        LayerA();
        return Ok();
    }

    private static void LayerA() => LayerB();
    private static void LayerB() => LayerC();
    private static void LayerC() => LayerD();
    private static void LayerD() => LayerE();
    private static void LayerE()
    {
        var items = new List<string> { "a", "b" };
        throw new ArgumentOutOfRangeException(
            nameof(items),
            "Index was out of range inside deep call stack — simulated for stack-trace extraction.");
    }

    // POST /api/products/bulk — creates multiple products, fails on invalid entries
    [HttpPost("bulk")]
    public async Task<IActionResult> BulkCreate([FromBody] List<BulkProductItem> requests)
    {
        using var span = tracer.StartActivity("products.bulk_create", ActivityKind.Internal);
        span?.SetTag("bulk.count", requests.Count);

        var created = new List<object>();
        var failed  = new List<object>();

        foreach (var request in requests)
        {
            if (string.IsNullOrWhiteSpace(request.Name) || request.Price < 0)
            {
                logger.LogWarning("Bulk create: skipping invalid item {Name}", request.Name);
                failed.Add(new { request.Name, reason = "Invalid name or price" });
                continue;
            }

            var product = new Product
            {
                Name        = request.Name!,
                Description = request.Description,
                Price       = request.Price,
                Stock       = request.Stock,
                CreatedAt   = DateTime.UtcNow,
                UpdatedAt   = DateTime.UtcNow,
            };
            db.Products.Add(product);
            created.Add(new { product.Name, product.Price });
        }

        await db.SaveChangesAsync();
        metrics.Counter("products.bulk.created").Add(created.Count);
        metrics.Counter("products.bulk.failed").Add(failed.Count);
        span?.SetTag("bulk.created", created.Count);
        span?.SetTag("bulk.failed", failed.Count);

        if (failed.Count > 0)
            span?.SetStatus(ActivityStatusCode.Error, $"{failed.Count} item(s) failed validation");

        logger.LogInformation("Bulk create: {Created} created, {Failed} failed",
            created.Count, failed.Count);

        return StatusCode(failed.Count > 0 ? 207 : 201,
            new { created, failed });
    }

}

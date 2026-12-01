using System.Security.Claims;
using System.Threading.RateLimiting;
using Atendimento;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var dataDirectory = Path.GetFullPath(builder.Configuration["DataDirectory"] ?? Path.Combine(builder.Environment.ContentRootPath, "data"));
Directory.CreateDirectory(dataDirectory);
builder.Services.AddDbContext<AppDb>(o => o.UseSqlite($"Data Source={Path.Combine(dataDirectory, "atendimento.db")};Default Timeout=30"));
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDirectory, "keys")))
    .SetApplicationName("AtendimentoPedidos");
builder.Services.AddScoped<IPasswordHasher<Account>, PasswordHasher<Account>>();
builder.Services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210000);
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o => {
    o.Cookie.Name = "atendimento.session";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = false;
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization(o => {
    o.AddPolicy("store", p => p.RequireRole("store"));
    o.AddPolicy("customer", p => p.RequireRole("user"));
});
builder.Services.AddAntiforgery(o => {
    o.HeaderName = "X-CSRF-TOKEN";
    o.Cookie.Name = "atendimento.csrf";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
builder.Services.AddRateLimiter(o => {
    o.RejectionStatusCode = 429;
    o.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

var app = builder.Build();
using (var scope = app.Services.CreateScope()) {
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    db.Database.EnsureCreated();
    db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
}
if (!app.Environment.IsDevelopment()) { app.UseHsts(); app.UseHttpsRedirection(); }
app.Use(async (context, next) => {
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "same-origin";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    if (context.Request.Path.StartsWithSegments("/api")) context.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.Use(async (context, next) => {
    if (context.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(context.Request.Method)
        && !HttpMethods.IsHead(context.Request.Method) && !HttpMethods.IsOptions(context.Request.Method)) {
        try { await context.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context); }
        catch (AntiforgeryValidationException) {
            context.Response.StatusCode = 400;
            await context.Response.WriteAsJsonAsync(new { error = "Sessão de formulário expirada. Atualize a página e tente novamente." });
            return;
        }
    }
    try { await next(); }
    catch (DbUpdateConcurrencyException) {
        context.Response.StatusCode = 409;
        await context.Response.WriteAsJsonAsync(new { error = "Os dados mudaram em outra sessão. Atualize e tente novamente." });
    }
});
app.UseDefaultFiles();
app.UseStaticFiles();
var api = app.MapGroup("/api");
api.MapGet("/health", () => Results.Ok(new { status = "ok", whatsAppAvailable = false }));
api.MapGet("/session", async (HttpContext context, IAntiforgery csrf, AppDb db) => {
    var token = csrf.GetAndStoreTokens(context).RequestToken;
    var id = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
    var account = Guid.TryParse(id, out var uid) ? await db.Accounts.FindAsync(uid) : null;
    return Results.Ok(new { user = account is null ? null : Rules.PublicUser(account), csrfToken = token });
});
api.MapPost("/auth/register", async (RegisterInput input, AppDb db, IPasswordHasher<Account> hasher, HttpContext context) => {
    if (!Rules.TextValid(input.Name, 2, 100) || !Rules.EmailValid(input.Email)
        || input.Password is not { Length: >= 12 and <= 128 } || input.Role is not ("user" or "store"))
        return Results.BadRequest(new { error = "Informe nome, e-mail válido, senha de 12 a 128 caracteres e tipo de conta." });
    var normalized = input.Email!.Trim().ToUpperInvariant();
    if (await db.Accounts.AnyAsync(a => a.NormalizedEmail == normalized))
        return Results.Conflict(new { error = "Já existe uma conta com esse e-mail." });
    var account = new Account { Name = input.Name!.Trim(), Email = input.Email.Trim(), NormalizedEmail = normalized, Role = input.Role };
    account.PasswordHash = hasher.HashPassword(account, input.Password);
    db.Accounts.Add(account);
    try { await db.SaveChangesAsync(); }
    catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19 }) {
        return Results.Conflict(new { error = "Já existe uma conta com esse e-mail." });
    }
    await SignIn(context, account);
    return Results.Created("/api/session", Rules.PublicUser(account));
}).RequireRateLimiting("auth");
api.MapPost("/auth/login", async (LoginInput input, AppDb db, IPasswordHasher<Account> hasher, HttpContext context) => {
    if (!Rules.EmailValid(input.Email) || input.Password is not { Length: >= 1 and <= 128 })
        return Results.BadRequest(new { error = "Informe e-mail e senha válidos." });
    var normalized = input.Email!.Trim().ToUpperInvariant();
    var account = await db.Accounts.SingleOrDefaultAsync(a => a.NormalizedEmail == normalized);
    // Also hash a nonexistent account to avoid a fast account-existence oracle.
    if (account is null) {
        hasher.HashPassword(new Account(), input.Password);
        return Results.Json(new { error = "E-mail ou senha inválidos." }, statusCode: 401);
    }
    var result = hasher.VerifyHashedPassword(account, account.PasswordHash, input.Password);
    if (result == PasswordVerificationResult.Failed)
        return Results.Json(new { error = "E-mail ou senha inválidos." }, statusCode: 401);
    if (result == PasswordVerificationResult.SuccessRehashNeeded) {
        account.PasswordHash = hasher.HashPassword(account, input.Password);
        await db.SaveChangesAsync();
    }
    await SignIn(context, account);
    return Results.Ok(Rules.PublicUser(account));
}).RequireRateLimiting("auth");
api.MapPost("/auth/logout", async (HttpContext context) => {
    await context.SignOutAsync();
    return Results.NoContent();
});

api.MapGet("/products", async (AppDb db) => Results.Ok((await db.Products.AsNoTracking()
    .Include(p => p.Store).Where(p => p.Active).OrderBy(p => p.Store.Name).ThenBy(p => p.Name).ToListAsync()).Select(Rules.PublicProduct)));
api.MapGet("/store/products", async (HttpContext context, AppDb db) => {
    var uid = UserId(context);
    return Results.Ok((await db.Products.AsNoTracking().Include(p => p.Store)
        .Where(p => p.StoreId == uid && p.Active).OrderBy(p => p.Name).ToListAsync()).Select(Rules.PublicProduct));
}).RequireAuthorization("store");
api.MapPost("/store/products", async (ProductInput input, HttpContext context, AppDb db) => {
    if (!Rules.ProductValid(input)) return Results.BadRequest(new { error = "Confira nome, preço em centavos e estoque inteiro não negativo." });
    var product = new Product { StoreId = UserId(context), Name = input.Name!.Trim(), Category = input.Category?.Trim() ?? "", PriceCents = input.PriceCents, Stock = input.Stock };
    db.Products.Add(product);
    await db.SaveChangesAsync();
    return Results.Created($"/api/products/{product.Id}", new { product.Id });
}).RequireAuthorization("store");
api.MapPut("/store/products/{id:guid}", async (Guid id, ProductInput input, HttpContext context, AppDb db) => {
    if (!Rules.ProductValid(input)) return Results.BadRequest(new { error = "Confira nome, preço e estoque." });
    var uid = UserId(context);
    var p = await db.Products.SingleOrDefaultAsync(p => p.Id == id && p.StoreId == uid && p.Active);
    if (p is null) return Results.NotFound();
    if (p.Version != input.Version) return Results.Conflict(new { error = "Produto alterado em outra sessão. Atualize a lista." });
    p.Name = input.Name!.Trim(); p.Category = input.Category?.Trim() ?? "";
    p.PriceCents = input.PriceCents; p.Stock = input.Stock; p.Version++;
    await db.SaveChangesAsync();
    return Results.NoContent();
}).RequireAuthorization("store");
api.MapDelete("/store/products/{id:guid}", async (Guid id, int version, HttpContext context, AppDb db) => {
    var uid = UserId(context);
    var p = await db.Products.SingleOrDefaultAsync(p => p.Id == id && p.StoreId == uid && p.Active);
    if (p is null) return Results.NotFound();
    if (p.Version != version) return Results.Conflict(new { error = "Produto alterado. Atualize a lista." });
    p.Active = false; p.Version++;
    await db.SaveChangesAsync();
    return Results.NoContent();
}).RequireAuthorization("store");

api.MapPost("/orders", async (OrderInput input, HttpContext context, AppDb db) => {
    if (input.Items is not { Count: >= 1 and <= 30 } || input.Items.Any(i => i.Quantity is < 1 or > 100)
        || input.Items.Select(i => i.ProductId).Distinct().Count() != input.Items.Count)
        return Results.BadRequest(new { error = "Envie de 1 a 30 produtos distintos, com quantidade entre 1 e 100." });
    // A SQLite write transaction serializes inventory changes, including concurrent checkouts.
    await using var transaction = await db.Database.BeginTransactionAsync();
    var ids = input.Items.Select(i => i.ProductId).ToArray();
    var products = await db.Products.Where(p => ids.Contains(p.Id) && p.Active).ToListAsync();
    if (products.Count != ids.Length || products.Select(p => p.StoreId).Distinct().Count() != 1)
        return Results.BadRequest(new { error = "Escolha produtos disponíveis de uma única loja por pedido." });
    var order = new Order { CustomerId = UserId(context), StoreId = products[0].StoreId };
    foreach (var item in input.Items) {
        var p = products.Single(p => p.Id == item.ProductId);
        if (p.Stock < item.Quantity) return Results.Conflict(new { error = $"Estoque insuficiente para {p.Name}." });
        p.Stock -= item.Quantity; p.Version++;
        order.Items.Add(new OrderItem { ProductId = p.Id, Name = p.Name, UnitPriceCents = p.PriceCents, Quantity = item.Quantity });
    }
    var total = order.Items.Sum(i => (long)i.UnitPriceCents * i.Quantity);
    if (total > int.MaxValue) return Results.BadRequest(new { error = "Valor do pedido excede o limite permitido." });
    order.TotalCents = (int)total;
    db.Orders.Add(order);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Created($"/api/orders/{order.Id}", new { order.Id, order.TotalCents, order.Status });
}).RequireAuthorization("customer");
api.MapGet("/orders", async (HttpContext context, AppDb db) => {
    var uid = UserId(context);
    var store = context.User.IsInRole("store");
    var orders = db.Orders.AsNoTracking().Include(o => o.Store).Include(o => o.Customer).Include(o => o.Items)
        .Where(o => store ? o.StoreId == uid : o.CustomerId == uid);
    return Results.Ok((await orders.OrderByDescending(o => o.CreatedAt).ToListAsync()).Select(Rules.PublicOrder));
}).RequireAuthorization();
api.MapPatch("/orders/{id:guid}/status", async (Guid id, StatusInput input, HttpContext context, AppDb db) => {
    await using var transaction = await db.Database.BeginTransactionAsync();
    var uid = UserId(context);
    var order = await db.Orders.Include(o => o.Items).SingleOrDefaultAsync(o => o.Id == id && o.StoreId == uid);
    if (order is null) return Results.NotFound();
    if (order.Version != input.Version) return Results.Conflict(new { error = "Pedido alterado em outra sessão. Atualize a lista." });
    if (!Rules.TransitionAllowed(order.Status, input.Status ?? ""))
        return Results.BadRequest(new { error = "Transição de pedido inválida." });
    if (input.Status == "cancelled") {
        foreach (var item in order.Items) {
            var p = await db.Products.SingleAsync(p => p.Id == item.ProductId);
            if ((long)p.Stock + item.Quantity > 1000000) return Results.Conflict(new { error = "Não foi possível devolver o estoque: limite de unidades atingido." });
            p.Stock += item.Quantity; p.Version++;
        }
    }
    order.Status = input.Status!; order.Version++;
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.NoContent();
}).RequireAuthorization("store");
api.MapFallback(() => Results.NotFound());
app.MapFallbackToFile("index.html");
app.Run();

static Guid UserId(HttpContext context) => Guid.Parse(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
static Task SignIn(HttpContext context, Account account) => context.SignInAsync(
    CookieAuthenticationDefaults.AuthenticationScheme,
    new ClaimsPrincipal(new ClaimsIdentity(new[] {
        new Claim(ClaimTypes.NameIdentifier, account.Id.ToString()),
        new Claim(ClaimTypes.Name, account.Name), new Claim(ClaimTypes.Role, account.Role)
    }, CookieAuthenticationDefaults.AuthenticationScheme)));

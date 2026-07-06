using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("ProjectManagement")
    ?? "Data Source=project-management.sqlite";

builder.Services.AddDbContextFactory<ApplicationDbContext>(c =>
{
    c.UseSqlite(connectionString);
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

await ResetDatabase(app.Services);

if (args.Contains("--verify"))
{
    var result = await RunTableSplitScenario(app.Services);
    Console.WriteLine(
        $"Verified task {result.TaskId}: {result.TaskName}, {result.Description}, {result.SomeOtherProperty}");
    return;
}

app.UseDeveloperExceptionPage();
app.UseSwagger();
app.UseSwaggerUI(o =>
{
    o.SwaggerEndpoint("/swagger/v1/swagger.json", "v1");
    o.RoutePrefix = string.Empty;
});

app.MapGet("endpoint", async (IServiceProvider services) =>
{
    var result = await RunTableSplitScenario(services);
    return Results.Json(result);
});

app.Run();

static async Task ResetDatabase(IServiceProvider services)
{
    var factory = services.GetRequiredService<IDbContextFactory<ApplicationDbContext>>();
    await using var dbContext = await factory.CreateDbContextAsync();
    await dbContext.Database.EnsureDeletedAsync();
    await dbContext.Database.EnsureCreatedAsync();
}

static async Task<TableSplitScenarioResult> RunTableSplitScenario(IServiceProvider services)
{
    var factory = services.GetRequiredService<IDbContextFactory<ApplicationDbContext>>();

    int taskId;
    await using (var dbContext = await factory.CreateDbContextAsync())
    {
        var company = new Company();
        dbContext.Set<Company>().Add(company);
        await dbContext.SaveChangesAsync();

        var taskAll = new TaskAll
        {
            Company = company,
            Name = "Test",
            SomeOtherProperty = "ABC",
            StartDate = new DateTime(2026, 7, 6),
            Description = "NoDescription",
        };
        dbContext.Set<TaskAll>().Add(taskAll);
        await dbContext.SaveChangesAsync();
        taskId = taskAll.Id;
    }

    await using (var dbContext = await factory.CreateDbContextAsync())
    {
        var taskRequired = await dbContext.Set<TaskRequired>().SingleAsync(t => t.Id == taskId);
        taskRequired.Name = "Renamed";

        var taskGeneral = await dbContext.Set<TaskGeneral>().SingleAsync(t => t.Id == taskId);
        taskGeneral.Description = "Description";

        await dbContext.SaveChangesAsync();
    }

    await using (var dbContext = await factory.CreateDbContextAsync())
    {
        var newTaskAll = await dbContext.Set<TaskAll>()
            .Include(t => t.Required)
            .Include(t => t.General)
            .AsNoTracking()
            .SingleAsync(t => t.Id == taskId);

        if (newTaskAll.Name != "Renamed")
            throw new InvalidOperationException($"Expected Name to be Renamed, got {newTaskAll.Name}.");
        if (newTaskAll.Description != "Description")
            throw new InvalidOperationException($"Expected Description to be Description, got {newTaskAll.Description}.");
        if (newTaskAll.SomeOtherProperty != "ABC")
            throw new InvalidOperationException(
                $"Expected SomeOtherProperty to be ABC, got {newTaskAll.SomeOtherProperty}.");
        if (newTaskAll.Required.Name != "Renamed")
            throw new InvalidOperationException($"Expected Required.Name to be Renamed, got {newTaskAll.Required.Name}.");
        if (newTaskAll.General.Description != "Description")
            throw new InvalidOperationException(
                $"Expected General.Description to be Description, got {newTaskAll.General.Description}.");

        return new TableSplitScenarioResult(
            newTaskAll.Id,
            newTaskAll.Name,
            newTaskAll.Description,
            newTaskAll.SomeOtherProperty);
    }
}

public sealed record TableSplitScenarioResult(
    int TaskId,
    string TaskName,
    string? Description,
    string SomeOtherProperty);

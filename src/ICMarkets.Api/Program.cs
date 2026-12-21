using ICMarkets.Api;
using ICMarkets.Api.Common.BlockCypher;
using ICMarkets.Api.Common.Persistence;
using ICMarkets.Api.Features.FetchBlockchains;
using ICMarkets.Api.Features.GetBlockchainHistory;
using ICMarkets.Api.Features.Polling;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);

// Shared kernel
builder.Services.AddPersistence(builder.Configuration);
builder.Services.AddBlockCypher(builder.Configuration);

// Vertical slices: each feature registers its own handler and owns its endpoint, models and mapping
builder.Services.AddFetchBlockchains();
builder.Services.AddGetBlockchainHistory();
builder.Services.AddPolling(builder.Configuration);

builder.Services.AddApi(builder.Configuration);

var app = builder.Build();
await app.MigrateDatabaseAsync();
app.UseApi().Run();

public partial class Program;   // lets WebApplicationFactory<Program> start the app in the tests

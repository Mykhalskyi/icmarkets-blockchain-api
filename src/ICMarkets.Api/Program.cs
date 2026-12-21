using ICMarkets.Api.Common.BlockCypher;
using ICMarkets.Api.Common.Persistence;
using ICMarkets.Api.Features.FetchBlockchains;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);

// Shared kernel
builder.Services.AddPersistence(builder.Configuration);
builder.Services.AddBlockCypher(builder.Configuration);

// Vertical slices: each feature registers its own handler and owns its endpoint, models and mapping
builder.Services.AddFetchBlockchains();

var app = builder.Build();
app.Run();


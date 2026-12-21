using ICMarkets.Api.Common.BlockCypher;
using ICMarkets.Api.Common.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);

// Shared kernel
builder.Services.AddPersistence(builder.Configuration);
builder.Services.AddBlockCypher(builder.Configuration);

var app = builder.Build();
app.Run();


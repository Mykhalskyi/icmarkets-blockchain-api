using ICMarkets.Api.Common.BlockCypher;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);

// Shared kernel
builder.Services.AddBlockCypher(builder.Configuration);

var app = builder.Build();
app.Run();


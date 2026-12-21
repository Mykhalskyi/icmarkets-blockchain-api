# Blockchain history API

A .NET Web API that collects the current state of five blockchains from the
[BlockCypher](https://www.blockcypher.com/dev/) API, stores every response in a database with the
time of the request (`CreatedAt`), and exposes the stored history, newest first, through a read-only
Swagger-documented API.

| Chain | Source endpoint |
|---|---|
| Ethereum | `https://api.blockcypher.com/v1/eth/main` |
| Dash | `https://api.blockcypher.com/v1/dash/main` |
| Bitcoin | `https://api.blockcypher.com/v1/btc/main` |
| Bitcoin testnet3 | `https://api.blockcypher.com/v1/btc/test3` |
| Litecoin | `https://api.blockcypher.com/v1/ltc/main` |

## Run locally

Requires the .NET 10 SDK (the solution targets `net10.0`, which satisfies "≥ .NET 6").

```bash
dotnet run --project src/ICMarkets.Api --launch-profile http   # http://localhost:5259/swagger
```

The SQLite database (`blockchain.db`) is created and migrated automatically on startup.
Launch profiles: `http`, `https`, `production`, `Container (Dockerfile)`.

### BlockCypher token (optional)

Reading works without a token. A token is tied to your account instead of only your IP address.
Never put it in `appsettings.json`:

```bash
dotnet user-secrets set "BlockCypher:Token" "<token>" --project src/ICMarkets.Api   # local runs
export BlockCypher__Token=<token>                                                  # any other environment
```

A wrong token is not reported as such: BlockCypher answers HTTP 429 (`Limits reached`) instead of 401, so the
log shows `rate limited (HTTP 429)` and the circuit opens, exactly as when the quota is used up. If that appears
right after you set a token, check the token first.

## Run with Docker (Linux container)

```bash
docker compose up --build            # http://localhost:8080/swagger
BLOCKCYPHER_TOKEN=<token> docker compose up --build   # with a token
```

History is stored in the `blockchain-data` volume and survives container restarts. The container runs as
a non-root user (uid 1654) and reports `healthy` through the compose healthcheck.

**Use a named volume** (as compose does). If you mount a host directory instead (`-v ./data:/data`), it must be
writable by uid 1654, otherwise the application stops at start-up with `SQLite Error 14: unable to open database
file` (exit code 139): the directory belongs to your user, not to the container's. Fix it once with
`sudo chown 1654 ./data` (or `docker run --rm --user 0 -v ./data:/data --entrypoint chown <image> 1654 /data`).

## How it works

* A background service (`BlockchainPollingService`) runs **one independent polling loop per chain**: a slow or
  failing chain never delays the others, and each snapshot is saved as soon as it arrives. After a successful
  request a chain pauses for `Polling:MinDelayMilliseconds` (7.5 minutes by default: BlockCypher allows 1000 requests a day, and 86400 s / 450 s = 192 requests per chain,
  5 x 192 = 960 a day, which leaves a small reserve; 0 = as often as the request pacer allows).
* A response becomes one row with `CreatedAt` = the moment the request was made. **A response identical to the last
  stored one of that chain is not stored again**: the whole body is compared, because even within one block the
  mempool size, the peer count and the fees keep changing. So the history holds every observed change, and the
  row's `CreatedAt` is the first time that state was seen. The original JSON is kept in the `RawJson` column next to
  the typed columns.
* **Every failed request doubles that chain's pause** (1 s, 2 s, 4 s, 8 s, ... up to 60 minutes); the first
  success resets it. **The pause after a failure is never shorter than the pause after a success**
  (`Polling:MinDelayMilliseconds`): a failed request also used quota, so retrying sooner than a healthy chain
  would be polled makes no sense. With the default of 7.5 minutes the doubling therefore has no visible effect
  until the 9th failure in a row (512 s > 450 s); before that every retry comes after 7.5 minutes. Lower
  `MinDelayMilliseconds` (e.g. for tests) and the 1 s, 2 s, 4 s ... sequence shows. Chains back off independently,
  so one flaky chain (e.g. `btc/test3`) does not slow down the others. After HTTP 429 a shared
  [circuit breaker](#resilience-polly) pauses all requests.
* The HTTP API only **reads** the stored data.

| Method | Route | Description |
|---|---|---|
| GET | `/api/blockchains/{coin}/{chain}/history?limit=20&cursor=` | History of one chain, `createdAt` descending, `limit` 1-100. The response has `items` and `nextCursor`; pass `nextCursor` as `cursor` to read the next (older) page, it is `null` on the last page (keyset paging: every page costs the same however deep it is, and there is no total count). Chains: `eth/main`, `dash/main`, `btc/main`, `btc/test3`, `ltc/main`. Unknown chain: 404, bad `limit` or `cursor`: 400. |
| GET | `/health` | Health check (includes a database check). |
| GET | `/swagger` | Swagger UI (enabled in every environment, including Docker). |

## Tests

```bash
dotnet test
```

| Project | Scope | Contacts BlockCypher? |
|---|---|---|
| `ICMarkets.UnitTests` | Time parsing, mapping of the five captured real responses, back-off rules, command/query handlers on an in-memory SQLite database, request pacing | No |
| `ICMarkets.FunctionalTests` | The HTTP API through `WebApplicationFactory` on a temporary SQLite file: ordering, paging, 400/404, health, Swagger, CORS, read-only | No |
| `ICMarkets.IntegrationTests` | Real HTTP client against a local stub server (429, 5xx retries, bad JSON, token), the history query and unit of work on real SQLite created by the migrations, and the complete pipeline polling → database → API (including "token never appears in logs") | No (local stub only) |

## Configuration

Settings are validated at startup (`[Range]` attributes on the options classes): a wrong value stops the application with a clear message.

| Key | Default | Meaning |
|---|---|---|
| `ConnectionStrings:Default` | `Data Source=blockchain.db` | SQLite file |
| `Polling:Enabled` | `true` | Turn background collection on/off |
| `Polling:MinDelayMilliseconds` | `450000` | Pause after a successful request of a chain, also the minimum pause after a failure (0 = as often as possible) |
| `Polling:InitialBackoffSeconds` | `1` | Pause after the first failed request; doubles with each further failure. Never shorter than `Polling:MinDelayMilliseconds` |
| `Polling:MaxBackoffMinutes` | `60` | Upper limit of the pause after failures |
| `BlockCypher:Token` | *(empty)* | Optional API token |
| `BlockCypher:RequestsPerSecond` | `3` | Pacing of outgoing requests |
| `BlockCypher:MaxRetries` | `2` | Retries for timeouts and 5xx (never for 429) |
| `CircuitBreaker:FailureRatio` | `0.5` | Share of rate-limited (HTTP 429) requests in the sampling window that opens the circuit |
| `CircuitBreaker:MinimumThroughput` | `3` | Requests needed in the window before the ratio is evaluated (Polly minimum is 2) |
| `CircuitBreaker:SamplingDurationSeconds` | `30` | Length of the sampling window |
| `CircuitBreaker:InitialBreakSeconds` | `1` | First open period; doubles each time the probe fails |
| `CircuitBreaker:MaxBreakMinutes` | `60` | Upper limit of the open period |
| `Cors:AllowedOrigins` | *(empty = any)* | Origins allowed to read the API (GET only) |

## Rate limits: what was measured

BlockCypher's documented limits for a token are 3 requests/second, 100/hour and **1000/day**. The default pause of
7.5 minutes per chain means 5 x 192 = 960 requests a day, just inside the daily limit, and at most 1000 rows
a day (fewer, since identical responses are not stored). With `Polling:MinDelayMilliseconds=0` the application
would use the whole hourly quota (about 100 requests) within the first minute of every hour and then wait for
HTTP 429 to clear.

Measured behaviour (December 2026):

* HTTP 429 answers carry **no `Retry-After`** header and `x-ratelimit-remaining` is not a reliable
  counter, so the client cannot know when to retry. After a 429 the circuit breaker holds back all requests and the
  limited chain backs off exponentially, but never waits beyond the next full hour, when the documented hourly
  counter resets (`PollingSchedule`).
* The per-second limit was not enforced strictly, but requests are paced to 3/s anyway.
* Error bodies are JSON but sent as `text/plain`; the client does not depend on the content type.

## Resilience (Polly)

Every request to BlockCypher goes through two [Polly](https://www.pollydocs.org) pipelines (`Polly.Core`), shared by
all chains because all chains share one quota:

```
Retry (5xx / timeouts, exponential delay) ─► request pacer (3/s) ─► Circuit breaker (HTTP 429) ─► HTTP request
```

Circuit breaker (`BlockCypherResilience`):

```
Closed ──(failure ratio ≥ 50 % of ≥ 3 requests in 30 s)──► Open ──(break elapsed)──► Half-open
   ▲                                                        ▲                           │
   └──────────────────── probe succeeds ────────────────────┼───────────────────────────┤
                                                            └──── probe fails: break ×2 ┘
```

* **Only HTTP 429 counts.** The quota is the one thing all chains share. Temporary failures of a single chain
  (5xx, timeouts, network errors) are repeated by the retry pipeline and then backed off by that chain's own
  schedule: a sick chain, such as the unreliable testnet, must not block the healthy ones. Other 4xx answers and
  unparsable bodies are the request's or the chain's problem and are not counted either.
* **Open:** no HTTP request is sent; callers get `BlockCypherCircuitOpenException` with the remaining time, and the
  polling schedule waits exactly that long.
* **Half-open:** one probe request is let through. Success closes the circuit; failure reopens it for twice as long
  (1 s, 2 s, 4 s, ... up to `MaxBreakMinutes`). A break never extends past the hourly quota reset.
* Retries use the pacer too, and a 429 is never retried (waiting is the breaker's job).
* The breaker protects the shared upstream; the per-chain back-off in the polling schedule handles failures of a
  single chain.

## Design

Vertical slice architecture: the code is organised by feature, not by technical layer. A slice owns everything
its request needs (endpoint, request/response models, handler, mapping, registration); slices do not call each other,
and what they share lives in a small `Common` kernel.

```
src/ICMarkets.Api/
  Common/                          shared kernel (used by several slices)
    Chains/                          the five supported chains
    Persistence/                     AppDbContext, entities (BlockchainSnapshot + Utxo/Ethereum), migrations
    BlockCypher/                     typed HTTP client, request pacer, Polly retry + circuit breaker
    Messaging/                       ICommandHandler / IQueryHandler
  Features/
    FetchBlockchains/                command: ask BlockCypher for the given chains, store the snapshots (SnapshotFactory)
    GetBlockchainHistory/            query: GET api/blockchains/{coin}/{chain}/history (controller, request, cursor, DTOs, handler)
    Polling/                         background service, per-chain back-off schedule, options
  Program.cs                       composition: each slice has an AddXxx() registration
tests/                             Unit, Functional, Integration + captured sample responses
```

* **Patterns:** CQRS (hand-written command/query handlers, no extra library) and Unit of Work. In a vertical slice
  a handler talks to `AppDbContext` directly, and the context *is* the unit of work: `FetchBlockchains` adds all
  snapshots of a cycle and saves them once, in one transaction. A repository would be an abstraction shared by the
  slices, which is exactly the coupling this architecture avoids; the previous layered version
  (branch `clean-architecture`) had one.
* **Composition instead of inheritance:** `BlockchainSnapshot` is one concrete class that *has* its chain-specific
  fees: `UtxoFees` (fee per kB, BTC/LTC/DASH) or `EthereumFees` (gas, priority and base fee, ETH), the other one
  being null. EF stores them as columns of the same table (complex properties), so there is no type discriminator
  and no join; the ETH schema differs from the others, and gas values need 64-bit integers.
* **Async/parallel:** the five chains are requested concurrently (`Task.WhenAll`) behind a request pacer and a circuit breaker.
* **Storage details:** `CreatedAt` and `Time` are stored as UTC text, which sorts chronologically in
  SQLite (`DateTimeOffset` cannot be used in `ORDER BY` with the SQLite provider). The API's `time` has 8-9
  fractional digits, .NET keeps 7 — the raw JSON preserves the original. Fork fields are optional and nullable.
* **Validation, logging, serialization, mapping:** `[ApiController]` model validation (400 on bad paging),
  `ILogger`, System.Text.Json, explicit mapping inside each slice (`SnapshotFactory` writes, `BlockchainSnapshotDto.From` reads). Request logging of `HttpClient` is muted
  because the token travels in the query string.

## Migrations

```bash
dotnet tool restore
dotnet tool run dotnet-ef migrations add <Name> --project src/ICMarkets.Api --output-dir Common/Persistence/Migrations
```

## Interpretation of the task

"API endpoints that show all https requests into Swagger endpoints" was read as: the API (documented in
Swagger) shows the history of what was requested from each blockchain endpoint and stored. Data is
collected in the background instead of by an API call, to keep the API read-only and the data current.

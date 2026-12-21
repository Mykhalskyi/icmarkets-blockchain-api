namespace ICMarkets.Api.Common.BlockCypher;

/// <summary>A temporary failure of BlockCypher (5xx, timeout, network): worth a retry, never a reason to open the circuit.</summary>
internal sealed class TransientUpstreamException(string message, Exception? inner = null) : Exception(message, inner);

namespace PayLink.Application.Payments;

// The request itself is wrong (missing input, amount out of range): the API answers 400.
public sealed class RequestValidationException(string message) : ArgumentException(message);

// A live biller call (inquiry) failed or timed out: the API answers 503.
public sealed class BillerUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

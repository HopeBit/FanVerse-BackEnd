namespace FanVerse.Api.Authentication;

internal sealed class RegistrationEmailDeliveryException(Exception innerException)
    : Exception("Registration email delivery could not be confirmed.", innerException);

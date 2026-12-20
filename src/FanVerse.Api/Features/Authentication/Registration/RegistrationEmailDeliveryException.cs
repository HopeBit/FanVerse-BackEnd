namespace FanVerse.Api.Features.Authentication.Registration;

internal sealed class RegistrationEmailDeliveryException(Exception innerException)
    : Exception("Registration email delivery could not be confirmed.", innerException);

using MandiDirect.Models;
using Microsoft.Extensions.Logging;

namespace MandiDirect.Services;

public static class ControllerErrorHandler
{
    public const string GenericMessage = "Something went wrong, please try again.";

    public static string GetUserMessage(Exception exception, ILogger logger, string operation)
    {
        if (exception is BusinessRuleException businessRuleException)
            return businessRuleException.Message;

        logger.LogError(exception, "Unexpected error while performing {Operation}.", operation);
        return GenericMessage;
    }
}

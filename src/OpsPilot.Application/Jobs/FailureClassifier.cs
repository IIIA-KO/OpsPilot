using System.Data.Common;

namespace OpsPilot.Application.Jobs;

public static class FailureClassifier
{
    public static bool IsTransient(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is TransientJobException or TimeoutException or DbException { IsTransient: true })
            {
                return true;
            }
        }

        return false;
    }
}

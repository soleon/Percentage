using System.Configuration;
using System.IO;
using System.Runtime.ExceptionServices;

namespace Percentage.App.Properties;

internal sealed partial class Settings
{
    /// <inheritdoc />
    public override void Save()
    {
        // .NET catches the error of Windows and does not say why it cannot save the file.
        Exception? cause = null;
        var thread = Environment.CurrentManagedThreadId;

        // The same lock that the synchronized base class uses.
        lock (this)
        {
            AppDomain.CurrentDomain.FirstChanceException += OnException;
            try
            {
                base.Save();
            }
            catch (Exception ex)
            {
                // .NET marks values as saved before it writes the file, so without this a value whose save failed would
                // be missing from every later save. All of them, because a failed save can also remove the file.
                foreach (SettingsPropertyValue value in PropertyValues)
                {
                    value.IsDirty = true;
                }

                if (cause is not null && ex is ConfigurationErrorsException &&
                    ex.GetBaseException() is ConfigurationErrorsException)
                {
                    // The number, because the text of the cause is in the language of Windows.
                    throw new ConfigurationErrorsException($"{ex.Message} (0x{cause.HResult:X8})",
                        new AggregateException(ex, cause));
                }

                throw;
            }
            finally
            {
                AppDomain.CurrentDomain.FirstChanceException -= OnException;
            }
        }

        return;

        void OnException(object? sender, FirstChanceExceptionEventArgs e)
        {
            if (Environment.CurrentManagedThreadId != thread)
            {
                return;
            }

            if (e.Exception is ConfigurationErrorsException)
            {
                // .NET has given up. Later errors are only about its temporary files.
                AppDomain.CurrentDomain.FirstChanceException -= OnException;
            }
            else if (e.Exception is IOException or UnauthorizedAccessException)
            {
                cause = e.Exception;
            }
        }
    }
}

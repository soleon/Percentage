using System.Configuration;

namespace Percentage.App.Properties;

internal sealed partial class Settings
{
    /// <inheritdoc />
    public override void Save()
    {
        // The same lock that the synchronized base class uses.
        lock (this)
        {
            // .NET marks values as saved before it writes the file, so without this a value whose
            // save failed would be missing from every later save.
            var changed = PropertyValues.Cast<SettingsPropertyValue>().Where(value => value.IsDirty).ToArray();
            try
            {
                base.Save();
            }
            catch
            {
                foreach (var value in changed)
                {
                    value.IsDirty = true;
                }

                throw;
            }
        }
    }
}

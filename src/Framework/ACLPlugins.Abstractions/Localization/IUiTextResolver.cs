using System.Reflection;

namespace ACLPlugins.Abstractions.Localization;

public interface IUiTextResolver
{
    bool TryTranslate(string culture, Assembly? owner, string msgid, out string text);
}

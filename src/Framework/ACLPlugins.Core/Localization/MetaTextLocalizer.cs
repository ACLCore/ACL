using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using ACLPlugins.Abstractions.Localization;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Core.Localization;

public static class MetaTextLocalizer
{
    public static void Apply(EntityViewMeta? meta, Assembly? ownerAssembly)
    {
        if (meta == null) return;

        var culture = CultureInfo.CurrentUICulture.Name;
        if (string.IsNullOrWhiteSpace(culture) ||
            string.Equals(culture, UiText.DefaultCulture, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(meta.DomainName))
        {
            meta.DomainName = UiText.T(ownerAssembly, meta.DomainName);
        }

        if (meta.Groups != null)
        {
            foreach (var g in meta.Groups)
            {
                if (!string.IsNullOrWhiteSpace(g.Name))
                    g.Name = UiText.T(ownerAssembly, g.Name);
                if (!string.IsNullOrWhiteSpace(g.Description))
                    g.Description = UiText.T(ownerAssembly, g.Description);
            }
        }

        if (meta.Commands != null)
        {
            foreach (var cmd in meta.Commands)
            {
                if (!string.IsNullOrWhiteSpace(cmd.Label))
                    cmd.Label = UiText.T(ownerAssembly, cmd.Label);
                if (!string.IsNullOrWhiteSpace(cmd.Description))
                    cmd.Description = UiText.T(ownerAssembly, cmd.Description);
            }
        }

        if (meta.CommandGroups != null)
        {
            foreach (var group in meta.CommandGroups)
            {
                if (!string.IsNullOrWhiteSpace(group.Label))
                    group.Label = UiText.T(ownerAssembly, group.Label);
            }
        }

        var visitedProps = new HashSet<EntityPropertyMeta>(ReferenceEqualityComparer.Instance);
        LocalizeProperties(meta.Properties, ownerAssembly, visitedProps);
        LocalizeProperties(meta.QueryProperties, ownerAssembly, visitedProps);
        LocalizeProperties(meta.ListProperties, ownerAssembly, visitedProps);
        LocalizeProperties(meta.DetailProperties, ownerAssembly, visitedProps);
        LocalizeProperties(meta.ImportProperties, ownerAssembly, visitedProps);

        if (meta.Children != null)
        {
            foreach (var child in meta.Children)
            {
                if (!string.IsNullOrWhiteSpace(child.Label))
                    child.Label = UiText.T(ownerAssembly, child.Label);
            }
        }

        if (meta.FilterTree != null && !string.IsNullOrWhiteSpace(meta.FilterTree.Title))
        {
            meta.FilterTree.Title = UiText.T(ownerAssembly, meta.FilterTree.Title);
        }

        if (meta.ComputedFields != null)
        {
            foreach (var cf in meta.ComputedFields)
            {
                if (!string.IsNullOrWhiteSpace(cf.Label))
                    cf.Label = UiText.T(ownerAssembly, cf.Label);
            }
        }

        LocalizeLayout(meta.Layout, ownerAssembly);
    }

    private static void LocalizeProperties(
        List<EntityPropertyMeta>? props,
        Assembly? ownerAssembly,
        HashSet<EntityPropertyMeta> visited)
    {
        if (props == null) return;

        foreach (var prop in props)
        {
            if (prop == null || !visited.Add(prop)) continue;

            if (!string.IsNullOrWhiteSpace(prop.Label))
                prop.Label = UiText.T(ownerAssembly, prop.Label);

            if (!string.IsNullOrWhiteSpace(prop.Group))
                prop.Group = UiText.T(ownerAssembly, prop.Group);

            if (!string.IsNullOrWhiteSpace(prop.Tooltip))
                prop.Tooltip = UiText.T(ownerAssembly, prop.Tooltip);

            if (!string.IsNullOrWhiteSpace(prop.ConfirmOnChange))
                prop.ConfirmOnChange = UiText.T(ownerAssembly, prop.ConfirmOnChange);

            if (prop.EnumOptions != null)
            {
                foreach (var opt in prop.EnumOptions)
                {
                    if (!string.IsNullOrWhiteSpace(opt.Label))
                        opt.Label = UiText.T(ownerAssembly, opt.Label);
                }
            }

            if (prop.DynamicRules != null)
            {
                foreach (var rule in prop.DynamicRules)
                {
                    if (!string.IsNullOrWhiteSpace(rule.Message))
                        rule.Message = UiText.T(ownerAssembly, rule.Message);
                }
            }

            if (prop.ValidationRules != null)
            {
                foreach (var vr in prop.ValidationRules)
                {
                    if (!string.IsNullOrWhiteSpace(vr.Message))
                        vr.Message = UiText.T(ownerAssembly, vr.Message);
                }
            }
        }
    }

    private static void LocalizeLayout(LayoutNodeMeta? node, Assembly? ownerAssembly)
    {
        if (node == null) return;
        if (!string.IsNullOrWhiteSpace(node.Title))
        {
            node.Title = UiText.T(ownerAssembly, node.Title);
        }
        if (node.Nodes == null) return;
        foreach (var child in node.Nodes)
        {
            LocalizeLayout(child, ownerAssembly);
        }
    }
}

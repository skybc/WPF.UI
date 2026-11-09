// This Source Code Form is subject to the terms of the MIT License.
// If a copy of the MIT was not distributed with this file, You can obtain one at https://opensource.org/licenses/MIT.
// Copyright (C) Leszek Pomianowski and WPF UI Contributors.
// All Rights Reserved.

using System.Reflection;
using System.Reflection.Emit;
using Wpf.Ui.Controls;

namespace Wpf.Ui.Gallery.ViewModels.Pages.Layout;

/// <summary>
/// Generates objects with a large number of [PropertyPanel] properties at runtime.
/// </summary>
public static class LargeObjectFactory
{
    private const int GroupSize = 60;

    public static object Create(string typeName, int propertyCount)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("PropertyPanelDemo_" + typeName), AssemblyBuilderAccess.Run);
        var module = assembly.DefineDynamicModule("Main");
        var type = module.DefineType(typeName, TypeAttributes.Public | TypeAttributes.Class);
        type.DefineDefaultConstructor(MethodAttributes.Public);

        var attrCtor = typeof(PropertyPanelAttribute).GetConstructor(Type.EmptyTypes)!;
        var attrProps = new[]
        {
            typeof(PropertyPanelAttribute).GetProperty(nameof(PropertyPanelAttribute.DisplayName))!,
            typeof(PropertyPanelAttribute).GetProperty(nameof(PropertyPanelAttribute.GroupName))!,
            typeof(PropertyPanelAttribute).GetProperty(nameof(PropertyPanelAttribute.Order))!,
        };

        var propertyTypes = new[] { typeof(string), typeof(int), typeof(bool), typeof(double) };

        for (int i = 0; i < propertyCount; i++)
        {
            var propType = propertyTypes[i % propertyTypes.Length];
            var name = $"Property{i:D4}";
            var field = type.DefineField("_" + name, propType, FieldAttributes.Private);
            var property = type.DefineProperty(name, PropertyAttributes.None, propType, null);

            const MethodAttributes accessorAttrs = MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig;

            var getter = type.DefineMethod("get_" + name, accessorAttrs, propType, Type.EmptyTypes);
            var il = getter.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldfld, field);
            il.Emit(OpCodes.Ret);

            var setter = type.DefineMethod("set_" + name, accessorAttrs, null, new[] { propType });
            il = setter.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Stfld, field);
            il.Emit(OpCodes.Ret);

            property.SetGetMethod(getter);
            property.SetSetMethod(setter);
            property.SetCustomAttribute(new CustomAttributeBuilder(
                attrCtor,
                Array.Empty<object>(),
                attrProps,
                new object[] { $"{typeName} Item {i:D4}", $"Group {i / GroupSize + 1:D2}", i }));
        }

        var created = type.CreateType();
        var instance = Activator.CreateInstance(created)!;
        foreach (var p in created.GetProperties())
        {
            if (p.PropertyType == typeof(string))
            {
                p.SetValue(instance, $"{typeName} {p.Name}");
            }
            else if (p.PropertyType == typeof(int))
            {
                p.SetValue(instance, p.Name.GetHashCode() % 100);
            }
            else if (p.PropertyType == typeof(double))
            {
                p.SetValue(instance, (p.Name.GetHashCode() % 1000) / 10d);
            }
        }

        return instance;
    }
}

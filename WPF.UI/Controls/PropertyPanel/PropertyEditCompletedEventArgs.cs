// This Source Code Form is subject to the terms of the MIT License.
// If a copy of the MIT was not distributed with this file, You can obtain one at https://opensource.org/licenses/MIT.
// Copyright (C) Leszek Pomianowski and WPF UI Contributors.
// All Rights Reserved.

namespace Wpf.Ui.Controls;

/// <summary>
/// Describes a failed write of a property to one target object during a batch commit.
/// </summary>
public sealed class PropertyEditFailure
{
    public PropertyEditFailure(object target, string propertyName, Exception exception)
    {
        this.Target = target;
        this.PropertyName = propertyName;
        this.Exception = exception;
    }

    public object Target { get; }

    public string PropertyName { get; }

    public Exception Exception { get; }
}

/// <summary>
/// Provides the result of a batch commit. A failure never rolls back targets that were already written.
/// </summary>
public sealed class PropertyEditCompletedEventArgs : EventArgs
{
    public PropertyEditCompletedEventArgs(int successCount, IReadOnlyList<PropertyEditFailure> failures)
    {
        this.SuccessCount = successCount;
        this.Failures = failures;
    }

    public int SuccessCount { get; }

    public IReadOnlyList<PropertyEditFailure> Failures { get; }
}

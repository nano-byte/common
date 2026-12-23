// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Collections;

namespace NanoByte.Common.Undo;

/// <summary>
/// Describes a property nested within the values of other properties (e.g., <c>Position.X</c>), addressed relative to the outermost object.
/// </summary>
/// <remarks>Setting a value also updates the outer properties if they hold value types or immutable objects.</remarks>
internal sealed class NestedPropertyDescriptor : PropertyDescriptor
{
    private readonly PropertyDescriptor[] _path;

    private PropertyDescriptor Leaf => _path[_path.Length - 1];

    /// <summary>
    /// Creates a new nested property descriptor.
    /// </summary>
    /// <param name="path">The properties to follow, starting with a property of the outermost object and ending with the nested property itself.</param>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public NestedPropertyDescriptor(params PropertyDescriptor[] path)
        : base(GetLeaf(path))
    {
        _path = [..path];
    }

    private static PropertyDescriptor GetLeaf(PropertyDescriptor[] path)
    {
        if (path == null) throw new ArgumentNullException(nameof(path));
        if (path.Length == 0) throw new ArgumentException("The path must not be empty.", nameof(path));
        return path[path.Length - 1];
    }

    /// <inheritdoc/>
    public override Type ComponentType => _path[0].ComponentType;

    /// <inheritdoc/>
    public override Type PropertyType => Leaf.PropertyType;

    /// <inheritdoc/>
    public override bool IsReadOnly => Leaf.IsReadOnly;

    /// <inheritdoc/>
    public override object? GetValue(object? component)
        => _path.Aggregate(component, (owner, property) => property.GetValue(owner));

    /// <inheritdoc/>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The property descriptors were already obtained using reflection.")]
    public override void SetValue(object? component, object? value)
        => SetValue(component ?? throw new ArgumentNullException(nameof(component)), ownerContext: null, index: 0, value);

    /// <summary>
    /// Sets the nested property starting at a specific position in the path.
    /// </summary>
    /// <param name="owner">The object holding the property at <paramref name="index"/>.</param>
    /// <param name="ownerContext">Describes the property holding <paramref name="owner"/>; <c>null</c> for the outermost object.</param>
    /// <param name="index">The current position in the path.</param>
    /// <param name="value">The value to set for the nested property.</param>
    /// <returns>The updated <paramref name="owner"/>. This is a new object if the owner is immutable.</returns>
    [RequiresUnreferencedCode("Uses type converters and reflection to discover properties.")]
    private object SetValue(object owner, OwnerContext? ownerContext, int index, object? value)
    {
        var property = _path[index];

        if (index != _path.Length - 1)
        {
            object inner = property.GetValue(owner) ?? throw new InvalidOperationException($"Cannot set '{Name}' because '{property.Name}' is null.");
            object newInner = SetValue(inner, new OwnerContext(owner, property), index + 1, value);

            // Mutable reference types have been updated in-place
            if (ReferenceEquals(inner, newInner) && !inner.GetType().IsValueType) return owner;

            value = newInner;
        }

        if (ownerContext?.PropertyDescriptor.Converter is {} ownerConverter && ownerConverter.GetCreateInstanceSupported(ownerContext))
        {
            var values = new Hashtable();
            foreach (PropertyDescriptor x in TypeDescriptor.GetProperties(owner))
                values[x.Name] = x.GetValue(owner);

            // Type converters may expose additional properties (e.g., for fields)
            if (ownerConverter.GetProperties(ownerContext, owner) is {} converterProperties)
            {
                foreach (PropertyDescriptor x in converterProperties)
                    values[x.Name] = x.GetValue(owner);
            }

            values[property.Name] = value;
            return ownerConverter.CreateInstance(ownerContext, values) ?? throw new InvalidOperationException($"Failed to create a new instance of {owner.GetType()}.");
        }

        property.SetValue(owner, value);
        return owner;
    }

    /// <inheritdoc/>
    public override bool CanResetValue(object component) => false;

    /// <inheritdoc/>
    public override void ResetValue(object component) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override bool ShouldSerializeValue(object component) => true;

    /// <summary>
    /// Tells a <see cref="TypeConverter"/> which property holds the value it is working on.
    /// </summary>
    /// <param name="instance">The object the property belongs to.</param>
    /// <param name="property">The property holding the value.</param>
    private sealed class OwnerContext(object instance, PropertyDescriptor property) : ITypeDescriptorContext
    {
        public object Instance => instance;
        public PropertyDescriptor PropertyDescriptor => property;
        public IContainer? Container => null;
        public object? GetService(Type serviceType) => null;
        public bool OnComponentChanging() => true;
        public void OnComponentChanged() {}
    }
}

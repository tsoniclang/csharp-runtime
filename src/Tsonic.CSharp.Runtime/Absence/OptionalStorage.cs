using System;
using System.Runtime.CompilerServices;

namespace Tsonic.CSharp.Runtime;

public interface IOptionalStorage<T, TStorage>
{
    static abstract TStorage Absent();
    static abstract TStorage Store(T value);
    static abstract bool IsAbsent(TStorage value);
    static abstract bool HasValue(TStorage value);
    static abstract T RequireValue(TStorage value);
}

public readonly struct ValueOptionalStorage<T> : IOptionalStorage<T, T?> where T : struct
{
    public static T? Absent() => null;
    public static T? Store(T value) => value;
    public static bool IsAbsent(T? value) => !value.HasValue;
    public static bool HasValue(T? value) => value.HasValue;
    public static T RequireValue(T? value) => value ?? throw new InvalidOperationException("Optional is absent.");
}

public readonly struct UnionOptionalStorage<T> : IOptionalStorage<T, T> where T : struct, IUnion
{
    public static T Absent() => default;
    public static T Store(T value) => value;
    public static bool IsAbsent(T value) => value.Value is null;
    public static bool HasValue(T value) => value.Value is not null;
    public static T RequireValue(T value) => HasValue(value) ? value : throw new InvalidOperationException("Optional is absent.");
}

public readonly struct NullableValueOptionalStorage<T> : IOptionalStorage<T?, T?> where T : struct
{
    public static T? Absent() => null;
    public static T? Store(T? value) => value;
    public static bool IsAbsent(T? value) => !value.HasValue;
    public static bool HasValue(T? value) => value.HasValue;
    public static T? RequireValue(T? value) => value.HasValue ? value : throw new InvalidOperationException("Optional is absent.");
}

public readonly struct ReferenceOptionalStorage<T> : IOptionalStorage<T, T?> where T : class?
{
    public static T? Absent() => null;
    public static T? Store(T value) => value;
    public static bool IsAbsent(T? value) => value is null;
    public static bool HasValue(T? value) => value is not null;
    public static T RequireValue(T? value) => value ?? throw new InvalidOperationException("Optional is absent.");
}

public readonly struct AbsentOptionalStorage : IOptionalStorage<object?, object?>
{
    public static object? Absent() => null;
    public static object? Store(object? value) => null;
    public static bool IsAbsent(object? value) => true;
    public static bool HasValue(object? value) => false;
    public static object? RequireValue(object? value) => throw new InvalidOperationException("Optional is absent.");
}

public readonly struct JsValueOptionalStorage : IOptionalStorage<TsValue, TsValue>
{
    public static TsValue Absent() => TsValue.from(null);
    public static TsValue Store(TsValue value) => value;
    public static bool IsAbsent(TsValue value) => value.isUndefined();
    public static bool HasValue(TsValue value) => !value.isUndefined();
    public static TsValue RequireValue(TsValue value) => !value.isUndefined() ? value : throw new InvalidOperationException("Optional is absent.");
}

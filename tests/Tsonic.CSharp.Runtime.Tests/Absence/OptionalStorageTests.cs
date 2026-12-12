using System;
using System.Runtime.CompilerServices;
using Tsonic.CSharp.Runtime;
using Xunit;

namespace Tsonic.CSharp.Runtime.Tests;

public class OptionalStorageTests
{
    private union Input(string, int);

    [Fact]
    public void NativeUnionUsesItsOwnAbsenceThroughGenericOperations()
    {
        Input[] values = new Input[2];
        Fill<Input, Input, UnionOptionalStorage<Input>>(values, 0);
        Assert.True(UnionOptionalStorage<Input>.HasValue(values[0]));
        Assert.Equal(0, UnionOptionalStorage<Input>.RequireValue(values[0]).Value);
        Assert.True(UnionOptionalStorage<Input>.IsAbsent(values[1]));
        Assert.Throws<InvalidOperationException>(() => UnionOptionalStorage<Input>.RequireValue(values[1]));
        string text = new string('a', 3);
        Fill<Input, Input, UnionOptionalStorage<Input>>(values, text);
        Assert.Same(text, values[0].Value);
    }

    [Fact]
    public void AbsenceIsDistinctFromZeroFalseAndEmptyString()
    {
        int? absent = ValueOptionalStorage<int>.Absent();
        int? zero = ValueOptionalStorage<int>.Store(0);
        Assert.True(ValueOptionalStorage<int>.IsAbsent(absent));
        Assert.False(ValueOptionalStorage<int>.HasValue(absent));
        Assert.True(ValueOptionalStorage<int>.HasValue(zero));
        Assert.False(ValueOptionalStorage<int>.IsAbsent(zero));
        Assert.Equal(0, ValueOptionalStorage<int>.RequireValue(zero));
        Assert.NotEqual(absent, zero);
        Assert.Throws<InvalidOperationException>(() => ValueOptionalStorage<int>.RequireValue(absent));
        Assert.True(ValueOptionalStorage<bool>.HasValue(false));
        Assert.False(ValueOptionalStorage<bool>.RequireValue(false));
        Assert.True(ReferenceOptionalStorage<string>.HasValue(""));
        Assert.Equal("", ReferenceOptionalStorage<string>.RequireValue(""));
    }

    [Fact]
    public void SourceAbsenceHasOneNativeValue()
    {
        Assert.Null(AbsentOptionalStorage.Absent());
        Assert.Null(AbsentOptionalStorage.Store(null));
        Assert.True(AbsentOptionalStorage.IsAbsent(null));
        Assert.False(AbsentOptionalStorage.HasValue(null));
        Assert.Throws<InvalidOperationException>(() => AbsentOptionalStorage.RequireValue(null));
        var broadNull = TsValue.from(null);
        var broadUndefined = TsValue.undefined();
        Assert.Null(broadNull.unwrap());
        Assert.Null(broadUndefined.unwrap());
        Assert.True(TsValue.ApplyDynamicBinaryBoolean(broadNull, "===", broadUndefined));
        Assert.True(JsValueOptionalStorage.IsAbsent(broadNull));
        Assert.True(JsValueOptionalStorage.IsAbsent(broadUndefined));
        Assert.Throws<InvalidOperationException>(() => JsValueOptionalStorage.RequireValue(broadUndefined));
        Assert.True(JsValueOptionalStorage.HasValue(TsValue.from(0)));
        Assert.True(JsValueOptionalStorage.HasValue(TsValue.from(false)));
        Assert.True(JsValueOptionalStorage.HasValue(TsValue.from("")));
    }

    [Fact]
    public void NativeIntegerValuesRemainExact()
    {
        foreach (var native in new[] { long.MinValue, -9007199254740993L, 0, 9007199254740993L, long.MaxValue })
        {
            var optional = ValueOptionalStorage<long>.Store(native);
            Assert.Equal(native, ValueOptionalStorage<long>.RequireValue(optional));
            Assert.Equal(native, optional);
            Assert.False(ValueOptionalStorage<long>.IsAbsent(optional));
            Assert.Equal(optional, ValueOptionalStorage<long>.Store(native));
            Assert.Equal(optional.GetHashCode(), ValueOptionalStorage<long>.Store(native).GetHashCode());
        }
    }

    [Fact]
    public void ReferencesRetainAliasing()
    {
        var reference = new MutableValue();
        var optional = ReferenceOptionalStorage<MutableValue>.Store(reference);
        reference.Count = 7;
        Assert.Same(reference, ReferenceOptionalStorage<MutableValue>.RequireValue(optional));
        Assert.Equal(7, ReferenceOptionalStorage<MutableValue>.RequireValue(optional).Count);
        Assert.Null(ReferenceOptionalStorage<MutableValue>.Absent());
        Assert.True(ReferenceOptionalStorage<MutableValue>.IsAbsent(null));
        Assert.Throws<InvalidOperationException>(() => ReferenceOptionalStorage<MutableValue>.RequireValue(null));
        Assert.Null(ReferenceOptionalStorage<string?>.Store(null));
        Assert.True(ReferenceOptionalStorage<string?>.IsAbsent(null));
    }

    [Fact]
    public void NullableStorageIsIdempotentAndNativeArraysRetainAliases()
    {
        Assert.Null(NullableValueOptionalStorage<long>.Store(null));
        Assert.Equal(9007199254740993L, NullableValueOptionalStorage<long>.Store(9007199254740993L));
        Assert.Throws<InvalidOperationException>(() => NullableValueOptionalStorage<long>.RequireValue(null));
        long?[] values = [0, null];
        var alias = values;
        Fill<long, long?, ValueOptionalStorage<long>>(values, 9007199254740993L);
        Assert.Same(values, alias);
        Assert.Equal(9007199254740993L, alias[0]);
        Assert.Null(alias[1]);
        var reference = new MutableValue();
        MutableValue?[] references = [null, null];
        Fill<MutableValue, MutableValue?, ReferenceOptionalStorage<MutableValue>>(references, reference);
        Assert.Same(reference, references[0]);
        Assert.Null(references[1]);
    }

    [Fact]
    public void StorageIsNativeAndTheOperationsWitnessHasNoManagedState()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<long?>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ValueOptionalStorage<long>>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ReferenceOptionalStorage<MutableValue>>());
        Assert.Equal(1, Unsafe.SizeOf<ValueOptionalStorage<long>>());
        Assert.Equal(IntPtr.Size, Unsafe.SizeOf<MutableValue?>());
    }

    [Fact]
    public void GenericConstructionAndProjectionAllocateNothing()
    {
        var warm = SumValues<long?, ValueOptionalStorage<long>>(1000);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = SumValues<long?, ValueOptionalStorage<long>>(10000);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(499500, warm);
        Assert.Equal(49995000, result);
        Assert.Equal(0, allocated);
    }

    private static void Fill<T, TStorage, TOperations>(TStorage[] values, T value)
        where TOperations : struct, IOptionalStorage<T, TStorage>
    {
        values[0] = TOperations.Store(value);
        values[1] = TOperations.Absent();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long SumValues<TStorage, TOperations>(int count)
        where TOperations : struct, IOptionalStorage<long, TStorage>
    {
        long sum = 0;
        for (var index = 0; index < count; index++)
        {
            var value = TOperations.Store(index);
            if (TOperations.HasValue(value)) sum += TOperations.RequireValue(value);
        }
        return sum;
    }

    private sealed class MutableValue
    {
        public int Count;
    }
}

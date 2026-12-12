using System;
using Xunit;

namespace Tsonic.CSharp.Runtime.Tests;

public sealed class NativeUnionValueTests
{
    private union Input(long, ulong, string, bool, TsArray);
    private union Outer(Input, double);

    [Fact]
    public void BroadBoundaryConsumesTheActualPayloadWithoutAnArmTag()
    {
        Input[] values = [9007199254740993L, ulong.MaxValue, "ready", false, default];
        var broad = Array.ConvertAll(values, choice => TsValue.from(choice.Value));
        Assert.Equal(9007199254740993L, TsValue.CastDynamic<long>(broad[0]));
        Assert.Equal(ulong.MaxValue, TsValue.CastDynamic<ulong>(broad[1]));
        Assert.Equal("ready", TsValue.CastDynamic<string>(broad[2]));
        Assert.Equal("string", TsValue.ApplyDynamicTypeof(broad[2]));
        Assert.False(TsValue.CastDynamic<bool>(broad[3]));
        Assert.True(broad[4].isUndefined());
    }

    [Fact]
    public void AnErasedArrayElementExposesTheOriginalNestedReference()
    {
        var reference = new TsArray();
        Input inner = reference;
        Outer outer = inner;
        object erased = outer;
        var broad = TsValue.from(erased);
        Assert.Same(reference, broad.unwrap());
        Assert.Same(reference, TsValue.UnwrapClosedValue(erased));
        Assert.Throws<TypeError>(() => TsValue.CastDynamic<string>(broad));
    }

    [Fact]
    public void ReferenceSelectionDoesNotAllocatePerOperation()
    {
        var reference = new TsArray();
        static int Count(TsArray source)
        {
            var matches = 0;
            for (var index = 0; index < 1024; index++)
            {
                Input choice = source;
                if (ReferenceEquals(source, TsValue.from(choice.Value).unwrap())) matches++;
            }
            return matches;
        }

        _ = Count(reference);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var count = Count(reference);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(1024, count);
        Assert.Equal(0, allocated);
    }
}

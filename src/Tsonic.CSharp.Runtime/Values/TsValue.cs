using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Tsonic.CSharp.Runtime
{
    /// <summary>
    /// Closed value carrier for values whose static TypeScript source type is broad.
    /// </summary>
    public readonly struct TsValue
    {
        private readonly object? _value;

        private TsValue(object? value)
        {
            _value = value;
        }

        public static TsValue from(object? value)
        {
            return new TsValue(UnwrapDynamicCarrier(value));
        }

        public static TsValue undefined()
        {
            return new TsValue(null);
        }

        public static TsValue CreateDynamicObject(params object?[] keyValues)
        {
            if (keyValues.Length % 2 != 0)
            {
                throw new ArgumentException("Dynamic object construction requires exact key/value pairs.", nameof(keyValues));
            }

            var target = new TsObject();
            for (var index = 0; index < keyValues.Length; index += 2)
            {
                if (keyValues[index] is not string key)
                {
                    throw new ArgumentException("Dynamic object construction requires string property keys.", nameof(keyValues));
                }
                target.WriteDynamicSlot(key, keyValues[index + 1]);
            }
            return from(target);
        }

        public object? unwrap()
        {
            return _value;
        }

        public bool isUndefined()
        {
            return _value is null;
        }

        public bool IsArray()
        {
            return _value is TsArray or IDynamicArray;
        }

        public int ArrayLength => _value switch
        {
            TsArray target => target.length,
            IDynamicArray target => target.Length,
            _ => throw new TypeError("A native array length requires an array backing.")
        };

        public TsValue ReadDynamicSlot(string key)
        {
            return _value switch
            {
                null => throw nullishReadError(key),
                TsObject target => target.ReadDynamicSlot(key),
                TsArray target => target.ReadDynamicSlot(key),
                TsFunction target => target.ReadDynamicSlot(key),
                Error target => readErrorSlot(target, key),
                Exception target => readExceptionSlot(target, key),
                IDynamicObject target => target.TryReadDynamicSlot(key, out var value) ? from(value) : undefined(),
                IDictionary<string, object?> target => target.TryGetValue(key, out var value) ? from(value) : undefined(),
                IReadOnlyDictionary<string, object?> target => target.TryGetValue(key, out var value) ? from(value) : undefined(),
                string target when key == "length" => from(target.Length),
                ITsClosedValueCarrier => throw new NotSupportedException("A closed identity carrier does not expose dynamic properties."),
                _ => undefined()
            };
        }

        public T ReadDynamicSlotAs<T>(string key)
        {
            return CastDynamic<T>(ReadDynamicSlot(key));
        }

        public TsValue ReadDynamicSlotOptional(string key)
        {
            return _value is null ? undefined() : ReadDynamicSlot(key);
        }

        public TsValue WriteDynamicSlot(string key, object? value)
        {
            var stored = from(value);
            switch (_value)
            {
                case null:
                    throw nullishWriteError(key);
                case TsObject target:
                    return target.WriteDynamicSlot(key, stored);
                case TsArray target:
                    return target.WriteDynamicSlot(key, stored);
                case TsFunction target:
                    return target.WriteDynamicSlot(key, stored);
                case IDynamicObject target:
                    target.WriteDynamicSlot(key, stored.unwrap());
                    return stored;
                case IDictionary<string, object?> target:
                    target[key] = stored.unwrap();
                    return stored;
                default:
                    throw new TypeError($"Cannot set property '{key}' on a closed non-object JavaScript carrier.");
            }
        }

        public TsValue ReadDynamicElement(object? key)
        {
            return ReadDynamicSlot(propertyKey(key));
        }

        public TsValue ReadDynamicElementOptional(Func<object?> key)
        {
            return _value is null ? undefined() : ReadDynamicElement(key());
        }

        public TsValue WriteDynamicElement(object? key, object? value)
        {
            return WriteDynamicSlot(propertyKey(key), value);
        }

        public TsValue InvokeDynamic(params object?[] arguments)
        {
            return invokeDynamicWithThis(undefined(), arguments);
        }

        public TsValue InvokeDynamicOptional(Func<object?[]> arguments)
        {
            return _value is null
                ? undefined()
                : invokeDynamicWithThis(undefined(), arguments());
        }

        public TsValue InvokeDynamicSlot(
            string key,
            bool optionalReceiver,
            bool optionalCall,
            Func<object?[]> arguments)
        {
            if (optionalReceiver && _value is null)
            {
                return undefined();
            }
            var callee = ReadDynamicSlot(key);
            if (optionalCall && callee._value is null)
            {
                return undefined();
            }
            return callee.invokeDynamicWithThis(this, arguments());
        }

        public TsValue InvokeDynamicElement(
            Func<object?> key,
            bool optionalReceiver,
            bool optionalCall,
            Func<object?[]> arguments)
        {
            if (optionalReceiver && _value is null)
            {
                return undefined();
            }
            var callee = ReadDynamicElement(key());
            if (optionalCall && callee._value is null)
            {
                return undefined();
            }
            return callee.invokeDynamicWithThis(this, arguments());
        }

        private TsValue invokeDynamicWithThis(
            TsValue receiver,
            object?[] arguments)
        {
            return _value is TsFunction target
                ? target.InvokeDynamicWithThis(receiver, arguments)
                : throw new TypeError("Value is not callable.");
        }

        public TsValue ConstructDynamic(params object?[] arguments)
        {
            return _value is TsFunction target
                ? target.ConstructDynamic(arguments)
                : throw new TypeError("Value is not a constructor.");
        }

        public static TsValue ApplyDynamicBinary(object? left, string op, object? right)
        {
            return op switch
            {
                "+" => plus(left, right),
                "-" or "*" or "/" or "%" => from(NativeNumbers.Binary(UnwrapDynamicCarrier(left), op, UnwrapDynamicCarrier(right))),
                _ => throw unsupportedOperator(op)
            };
        }

        public static TsValue ApplyDynamicLogical(object? left, string op, Func<object?> right)
        {
            var value = from(left);
            return op switch
            {
                "??" => value._value is null ? from(right()) : value,
                "&&" => truthy(value._value) ? from(right()) : value,
                "||" => truthy(value._value) ? value : from(right()),
                _ => throw unsupportedOperator(op)
            };
        }

        public static bool ApplyDynamicBinaryBoolean(TsValue left, string op, TsValue right)
        {
            return ApplyDynamicBinaryBoolean(left._value, op, right._value);
        }

        public static bool ApplyDynamicBinaryBoolean(object? left, string op, object? right)
        {
            return op switch
            {
                "==" or "===" => strictEquals(left, right),
                "!=" or "!==" => !strictEquals(left, right),
                "<" => tryCompare(left, right, out var lessThanComparison) && lessThanComparison < 0,
                "<=" => tryCompare(left, right, out var lessThanOrEqualComparison) && lessThanOrEqualComparison <= 0,
                ">" => tryCompare(left, right, out var greaterThanComparison) && greaterThanComparison > 0,
                ">=" => tryCompare(left, right, out var greaterThanOrEqualComparison) && greaterThanOrEqualComparison >= 0,
                _ => throw unsupportedOperator(op)
            };
        }

        public static TsValue ApplyDynamicUnary(object? operand, string op)
        {
            return op switch
            {
                "+" or "-" or "~" => from(NativeNumbers.Unary(UnwrapDynamicCarrier(operand), op)),
                _ => throw unsupportedOperator(op)
            };
        }

        public static bool ApplyDynamicUnaryBoolean(object? operand, string op)
        {
            return op switch
            {
                "!" => !truthy(UnwrapDynamicCarrier(operand)),
                _ => throw unsupportedOperator(op)
            };
        }

        public static TsValue ApplyDynamicVoid(object? operand)
        {
            _ = operand;
            return undefined();
        }

        public static string ApplyDynamicTypeof(TsValue operand) => ApplyDynamicTypeof(operand._value);

        public static string ApplyDynamicTypeof(object? operand)
        {
            var unwrapped = UnwrapDynamicCarrier(operand);
            return unwrapped switch
            {
                null => "object",
                bool => "boolean",
                string => "string",
                long or ulong or Int128 or UInt128 => "bigint",
                double or float or decimal or Half or int or uint or byte or sbyte or short or ushort or nint or nuint => "number",
                TsFunction => "function",
                _ => "object"
            };
        }

        public static bool ToDynamicBoolean(object? value)
        {
            return truthy(UnwrapDynamicCarrier(value));
        }

        public static bool IsDynamicInstanceOf<T>(object? value)
        {
            return UnwrapDynamicCarrier(value) is T;
        }

        public static T CastDynamic<T>(TsValue value) => CastDynamic<T>(value._value);

        public static T CastDynamic<T>(object? value)
        {
            var carrier = UnwrapDynamicCarrier(value);
            if (carrier is T typed) return typed;
            if (carrier is null)
            {
                if (default(T) is null) return default!;
                throw new TypeError("Cannot cast null or undefined to the requested closed value carrier.");
            }
            if (NativeNumbers.TryConvert<T>(carrier, out var result)) return result;
            throw new TypeError("TsValue cannot cross the requested typed boundary because the closed carrier value is not assignable.");
        }

        private static bool isSupported(object? value)
        {
            return value switch
            {
                null => true,
                bool => true,
                string => true,
                double => true,
                float => true,
                decimal => true,
                int => true,
                long => true,
                uint => true,
                ulong => true,
                byte => true,
                sbyte => true,
                short => true,
                ushort => true,
                Half or nint or nuint or Int128 or UInt128 => true,
                TsObject => true,
                TsArray => true,
                TsFunction => true,
                Task => true,
                IDynamicObject => true,
                Error => true,
                Exception => true,
                IDictionary<string, object?> => true,
                IReadOnlyDictionary<string, object?> => true,
                ITsClosedValueCarrier => true,
                _ => false
            };
        }

        private static TsValue plus(object? left, object? right)
        {
            var leftValue = UnwrapDynamicCarrier(left);
            var rightValue = UnwrapDynamicCarrier(right);
            return leftValue is string || rightValue is string
                ? from(toJsString(leftValue) + toJsString(rightValue))
                : from(NativeNumbers.Binary(leftValue, "+", rightValue));
        }

        private static bool tryCompare(object? left, object? right, out int comparison)
        {
            var leftValue = UnwrapDynamicCarrier(left);
            var rightValue = UnwrapDynamicCarrier(right);
            if (leftValue is string leftText && rightValue is string rightText)
            {
                comparison = string.CompareOrdinal(leftText, rightText);
                return true;
            }
            var result = NativeNumbers.Compare(leftValue, rightValue);
            comparison = result.GetValueOrDefault();
            return result.HasValue;
        }

        private static bool strictEquals(object? left, object? right)
        {
            var leftValue = UnwrapDynamicCarrier(left);
            var rightValue = UnwrapDynamicCarrier(right);
            if (NativeNumbers.IsNumber(leftValue) && NativeNumbers.IsNumber(rightValue))
                return NativeNumbers.Compare(leftValue, rightValue) == 0;
            if (ReferenceEquals(leftValue, rightValue))
            {
                return true;
            }
            if (leftValue is null || rightValue is null)
            {
                return false;
            }
            return leftValue.GetType() == rightValue.GetType() && Equals(leftValue, rightValue);
        }

        private static bool truthy(object? value)
        {
            return value switch
            {
                null => false,
                bool boolean => boolean,
                string text => text.Length > 0,
                double number => number != 0 && !double.IsNaN(number),
                float number => number != 0 && !float.IsNaN(number),
                decimal number => number != 0,
                int number => number != 0,
                long number => number != 0,
                uint number => number != 0,
                ulong number => number != 0,
                byte number => number != 0,
                sbyte number => number != 0,
                short number => number != 0,
                ushort number => number != 0,
                Half number => number != (Half)0 && !Half.IsNaN(number),
                nint number => number != 0,
                nuint number => number != 0,
                Int128 number => number != 0,
                UInt128 number => number != 0,
                _ => true
            };
        }

        private static string toJsString(object? value)
        {
            return value switch
            {
                null => "null",
                bool boolean => boolean ? "true" : "false",
                string text => text,
                double number => number.ToString(CultureInfo.InvariantCulture),
                float number => number.ToString(CultureInfo.InvariantCulture),
                decimal number => number.ToString(CultureInfo.InvariantCulture),
                int number => number.ToString(CultureInfo.InvariantCulture),
                long number => number.ToString(CultureInfo.InvariantCulture),
                uint number => number.ToString(CultureInfo.InvariantCulture),
                ulong number => number.ToString(CultureInfo.InvariantCulture),
                byte number => number.ToString(CultureInfo.InvariantCulture),
                sbyte number => number.ToString(CultureInfo.InvariantCulture),
                short number => number.ToString(CultureInfo.InvariantCulture),
                ushort number => number.ToString(CultureInfo.InvariantCulture),
                Half number => number.ToString(CultureInfo.InvariantCulture),
                nint number => number.ToString(CultureInfo.InvariantCulture),
                nuint number => number.ToString(CultureInfo.InvariantCulture),
                Int128 number => number.ToString(CultureInfo.InvariantCulture),
                UInt128 number => number.ToString(CultureInfo.InvariantCulture),
                _ => "[object Object]"
            };
        }

        private static TsValue readErrorSlot(Error error, string key)
        {
            return key switch
            {
                "name" => from(error.name),
                "message" => from(error.message),
                "stack" => error.stack is null ? undefined() : from(error.stack),
                _ => undefined()
            };
        }

        private static TsValue readExceptionSlot(Exception error, string key)
        {
            return key switch
            {
                "name" => from("Error"),
                "message" => from(error.Message),
                "stack" => error.StackTrace is null ? undefined() : from(error.StackTrace),
                _ => undefined()
            };
        }

        private static object? UnwrapDynamicCarrier(object? value)
        {
            var unwrapped = UnwrapClosedValue(value);
            if (!isSupported(unwrapped))
            {
                throw closedCarrierError();
            }
            return unwrapped;
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public static object? UnwrapClosedValue<T>(T value)
        {
            if (value is TsValue typed) return typed._value;
            if (value is not IUnion choice) return value;
            var payload = choice.Value;
            while (payload is IUnion nested) payload = nested.Value;
            return payload is TsValue broad ? broad._value : payload;
        }

        private static NotSupportedException unsupportedOperator(string op)
        {
            return new NotSupportedException($"TsValue has no closed native operation for '{op}'.");
        }

        internal static string propertyKey(object? key)
        {
            key = UnwrapDynamicCarrier(key);
            return key switch
            {
                null => "null",
                string value => value,
                bool value => value ? "true" : "false",
                byte value => value.ToString(CultureInfo.InvariantCulture),
                sbyte value => value.ToString(CultureInfo.InvariantCulture),
                short value => value.ToString(CultureInfo.InvariantCulture),
                ushort value => value.ToString(CultureInfo.InvariantCulture),
                int value => value.ToString(CultureInfo.InvariantCulture),
                uint value => value.ToString(CultureInfo.InvariantCulture),
                long value => value.ToString(CultureInfo.InvariantCulture),
                ulong value => value.ToString(CultureInfo.InvariantCulture),
                float value => value.ToString(CultureInfo.InvariantCulture),
                double value => value.ToString(CultureInfo.InvariantCulture),
                decimal value => value.ToString(CultureInfo.InvariantCulture),
                _ => throw new TypeError("Only closed primitive property keys are supported by TsValue.")
            };
        }

        private static NotSupportedException closedCarrierError()
        {
            return new NotSupportedException("TsValue requires a closed TypeScript runtime carrier.");
        }

        private static TypeError nullishReadError(string key)
        {
            return new TypeError($"Cannot read property '{key}' of null or undefined.");
        }

        private static TypeError nullishWriteError(string key)
        {
            return new TypeError($"Cannot set property '{key}' of null or undefined.");
        }
    }
}

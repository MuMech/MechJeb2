/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Linq;
using kOS.Safe.Encapsulation;
using kOS.Safe.Exceptions;
using kOS.Suffixed;
using MechJebLib.Primitives;
using MechJebLibBindings;
using static MechJebLib.Utils.Statics;

namespace MuMech.MechJebKos
{
    // Reads the arguments of an ADDONS:MJLIB function in order, as MechJebLib takes them: SI units, radians and right-handed
    // vectors. A missing, extra or wrong argument is a KOSException that shows how the function is called.
    //
    // MechJebLib mostly checks its inputs in Debug builds only, so a NaN or a negative mu has to be stopped here.
    internal sealed class ArgReader
    {
        private readonly string      _usage;
        private readonly Structure[] _args;
        private          int         _next;

        public ArgReader(string usage, Structure[] args)
        {
            _usage = usage;
            _args  = args;
        }

        /// <summary>True while there are arguments left, for the optional ones.</summary>
        public bool HasMore => _next < _args.Length;

        /// <summary>True when the next argument is a vector, for functions which take either a vector or a scalar.</summary>
        public bool NextIsVector => HasMore && _args[_next] is Vector;

        /// <summary>True when State can read what comes next, for functions which take something else instead.</summary>
        public bool NextIsState => HasMore && (_args[_next] is StateVectorBinding ||
            (_args[_next] is Vector && _next + 1 < _args.Length && _args[_next + 1] is Vector));

        public KOSException Error(string message) => new KOSException($"{_usage}: {message}");

        public void Done()
        {
            if (HasMore)
                throw Error($"too many arguments, {_args.Length} instead of {_next}.");
        }

        private Structure Next(string what) => HasMore ? _args[_next++] : throw Error($"{what} is missing.");

        private T Next<T>(string what, string expected) where T : Structure
        {
            Structure arg = Next(what);
            return arg as T ?? throw Error($"{what} must be {expected}, not a {arg.KOSName}.");
        }

        public Structure Any(string what) => Next(what);

        /// <summary>A finite number. A kOS time (TimeStamp or TimeSpan) counts as its seconds.</summary>
        public double Scalar(string what)
        {
            Structure arg = Next(what);
            switch (arg)
            {
                case ScalarValue scalar:
                    return KosArgs.Finite(scalar, $"{_usage}: {what}");
                case TimeBase time:
                    return KosArgs.Finite(time.ToUnixStyleTime(), $"{_usage}: {what}");
                default:
                    throw Error($"{what} must be a number, not a {arg.KOSName}.");
            }
        }

        public double Positive(string what)
        {
            double value = Scalar(what);
            return value > 0 ? value : throw Error($"{what} must be positive, not {value}.");
        }

        public double NonNegative(string what)
        {
            double value = Scalar(what);
            return value >= 0 ? value : throw Error($"{what} must not be negative, but is {value}.");
        }

        public double NonZero(string what)
        {
            double value = Scalar(what);
            return value != 0 ? value : throw Error($"{what} must not be zero.");
        }

        public int Int(string what)
        {
            double value = Scalar(what);
            return Math.Abs(value) < int.MaxValue && value == Math.Floor(value) ? (int)value : throw Error($"{what} must be a whole number, not {value}.");
        }

        /// <summary>An angle given in degrees, in radians.</summary>
        public double Angle(string what) => Deg2Rad(Scalar(what));

        public T Enum<T>(string what) where T : struct, Enum => KosArgs.ParseEnum<T>(Next<StringValue>(what, "a string"), what);

        /// <summary>A vector as the script gave it.</summary>
        public Vector RawVector(string what)
        {
            Vector v = Next<Vector>(what, "a vector");
            return MathLib.IsFinite(v) ? v : throw Error($"{what} must be a finite vector.");
        }

        /// <summary>A raw vector, as MechJebLib's.</summary>
        public V3 Vector(string what) => MathLib.ToV3(RawVector(what));

        /// <summary>A vector which is already in MechJebLib's frame.</summary>
        public V3 Unconverted(string what) => RawVector(what).ToVector3D().ToV3();

        /// <summary>A position, which can't be zero.</summary>
        public V3 Position(string what)
        {
            V3 r = Vector(what);
            return r != V3.zero ? r : throw Error($"{what} must not be zero: it is a position from the center of the body.");
        }

        /// <summary>A position and a velocity: either one state vector, or two vectors.</summary>
        public (V3 r, V3 v) State(string r = "r", string v = "v")
        {
            if (HasMore && _args[_next] is StateVectorBinding state)
            {
                _next++;
                if (!MathLib.IsFinite(state))
                    throw Error($"the state vector for {r}, {v} must be finite.");
                V3 position = MathLib.ToV3(state.Position);
                if (position == V3.zero)
                    throw Error($"{r} must not be zero: it is a position from the center of the body.");
                return (position, MathLib.ToV3(state.Velocity));
            }

            return (Position(r), Vector(v));
        }

        /// <summary>The next argument if it is an ELEMENTS, or null.</summary>
        public ElementsBinding? OptionalElements() => HasMore && _args[_next] is ElementsBinding ? (ElementsBinding)_args[_next++] : null;

        /// <summary>The optional last argument, a LEXICON with any of the options in <paramref name="allowed"/>.</summary>
        public Options OptionalOptions(params string[] allowed) =>
            new Options(this, HasMore ? Next<Lexicon>("options", "a LEXICON") : new Lexicon(), allowed);

        // The options are read by name, so each one can be left out.
        internal sealed class Options
        {
            private readonly ArgReader                     _reader;
            private readonly Dictionary<string, Structure> _values = new Dictionary<string, Structure>(StringComparer.OrdinalIgnoreCase);

            public Options(ArgReader reader, Lexicon lexicon, string[] allowed)
            {
                _reader = reader;
                foreach (KeyValuePair<Structure, Structure> pair in lexicon)
                {
                    string name = pair.Key.ToString();
                    if (!allowed.Contains(name, StringComparer.OrdinalIgnoreCase))
                        throw reader.Error($"unknown option \"{name}\". Expected one of: {string.Join(", ", allowed)}.");
                    _values[name] = pair.Value;
                }
            }

            public bool Bool(string name, bool defaultValue)
            {
                if (!_values.TryGetValue(name, out Structure value))
                    return defaultValue;
                return value is BooleanValue b ? b.Value : throw _reader.Error($"option {name} must be TRUE or FALSE, not a {value.KOSName}.");
            }

            /// <summary>NaN, MechJebLib's "not given", when the option isn't there.</summary>
            public double Scalar(string name) =>
                _values.TryGetValue(name, out Structure value) ? new ArgReader(_reader._usage, new[] { value }).Scalar($"option {name}") : double.NaN;
        }
    }
}

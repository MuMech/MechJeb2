/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using kOS.Safe.Encapsulation;
using kOS.Safe.Encapsulation.Suffixes;
using kOS.Safe.Exceptions;

namespace MuMech.MechJebKos
{
    // A suffix of ADDONS:MJLIB: a function of any number of arguments, some of them optional. (kOS has suffix classes for up to
    // three.) The function reads its arguments from an ArgReader; any it leaves unread are an error.
    //
    // kOS takes a suffix to be variadic when the method behind its delegate has a params argument, and a lambda never has one, so
    // the delegate has to be this class's own Invoke rather than the function.
    internal sealed class MathFunctionSuffix<TReturn> : SuffixBase where TReturn : Structure
    {
        private delegate TReturn Del(params Structure[] args);

        private readonly string                   _usage;
        private readonly Func<ArgReader, TReturn> _function;
        private readonly Del                      _del;

        /// <param name="usage">The call as a script writes it, optional arguments in brackets, for the error messages</param>
        /// <param name="function">Reads its arguments and returns the answer</param>
        /// <param name="description">What it does</param>
        public MathFunctionSuffix(string usage, Func<ArgReader, TReturn> function, string description) : base($"{usage}: {description}")
        {
            _usage    = usage;
            _function = function;
            _del      = Invoke;
        }

        protected override Delegate Delegate => _del;

        protected override object Call(object[] args) => Invoke((Structure[])args[0]);

        private TReturn Invoke(params Structure[] args)
        {
            var reader = new ArgReader(_usage, args);

            TReturn answer;
            try
            {
                answer = _function(reader);
            }
            catch (Exception e) when (!(e is KOSException))
            {
                throw new KOSException($"{_usage}: {MathLib.MessageOf(e)}");
            }

            reader.Done();

            // kOS only stops a NaN that is a bare scalar, and then doesn't say where it came from
            if (!MathLib.IsFinite(answer))
                throw new KOSException($"{_usage}: there is no answer for these arguments.");

            return answer;
        }
    }
}

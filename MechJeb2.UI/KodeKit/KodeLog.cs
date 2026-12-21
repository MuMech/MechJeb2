using System;
using UnityEngine;

namespace KodeKit
{
    /// <summary>
    /// KodeKit's lines in KSP's log, each starting with this copy's <see cref="KodeKitHost.LogTag"/>, so a log says which mod's copy
    /// wrote it. Every line KodeKit writes goes through here: an exception follows the tagged line that says what threw.
    /// </summary>
    internal static class KodeLog
    {
        public static void Info(string message) => Debug.Log(KodeKitHost.LogTag + " " + message);

        public static void Warning(string message) => Debug.LogWarning(KodeKitHost.LogTag + " " + message);

        public static void Error(string message) => Debug.LogError(KodeKitHost.LogTag + " " + message);

        /// <summary>The message, then the exception with its stack.</summary>
        public static void Error(string message, Exception e)
        {
            Error(message);
            Debug.LogException(e);
        }
    }
}

// Minimal NUnit-compatible shim used ONLY to run the edit-mode test files outside Unity
// (in this repository's CI / command line), where the NUnit package cannot be restored.
// Inside Unity the real NUnit (com.unity.ext.nunit) is used and this file is not included.
using System;
using System.Collections;

namespace NUnit.Framework
{
    [AttributeUsage(AttributeTargets.Class)] public sealed class TestFixtureAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class TestAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class SetUpAttribute : Attribute { }
    public delegate void TestDelegate();

    public sealed class AssertionException : Exception { public AssertionException(string m) : base(m) { } }

    public static class Assert
    {
        static void Fail(string what, string msg) => throw new AssertionException(what + (string.IsNullOrEmpty(msg) ? "" : " :: " + msg));
        static bool IsNumeric(object o) => o is int || o is float || o is double || o is long || o is short;
        static bool AreEq(object e, object a)
        {
            if (e == null || a == null) return e == a;
            if (IsNumeric(e) && IsNumeric(a)) return Convert.ToDouble(e) == Convert.ToDouble(a);
            return e.Equals(a);
        }
        public static void AreEqual(object expected, object actual, string message = null) { if (!AreEq(expected, actual)) Fail($"Expected {expected} but was {actual}", message); }
        public static void AreEqual(double expected, double actual, double delta, string message = null) { if (Math.Abs(expected - actual) > delta) Fail($"Expected {expected} +/- {delta} but was {actual}", message); }
        public static void AreNotEqual(object expected, object actual, string message = null) { if (AreEq(expected, actual)) Fail($"Expected not {expected}", message); }
        public static void AreSame(object expected, object actual, string message = null) { if (!ReferenceEquals(expected, actual)) Fail("Expected same instance", message); }
        public static void IsTrue(bool c, string message = null) { if (!c) Fail("Expected true", message); }
        public static void IsFalse(bool c, string message = null) { if (c) Fail("Expected false", message); }
        public static void IsNull(object o, string message = null) { if (o != null) Fail("Expected null", message); }
        public static void IsNotNull(object o, string message = null) { if (o == null) Fail("Expected not null", message); }
        static int Cmp(object a, object b) => Convert.ToDouble(a).CompareTo(Convert.ToDouble(b));
        public static void Greater(object a, object b, string message = null) { if (!(Cmp(a, b) > 0)) Fail($"Expected {a} > {b}", message); }
        public static void GreaterOrEqual(object a, object b, string message = null) { if (!(Cmp(a, b) >= 0)) Fail($"Expected {a} >= {b}", message); }
        public static void Less(object a, object b, string message = null) { if (!(Cmp(a, b) < 0)) Fail($"Expected {a} < {b}", message); }
        public static void LessOrEqual(object a, object b, string message = null) { if (!(Cmp(a, b) <= 0)) Fail($"Expected {a} <= {b}", message); }
        public static void Contains(object item, ICollection collection, string message = null)
        { foreach (var x in collection) if (AreEq(item, x)) return; Fail($"Collection does not contain {item}", message); }
        public static T Throws<T>(TestDelegate code, string message = null) where T : Exception
        {
            try { code(); }
            catch (T ex) { return ex; }
            catch (Exception ex) { Fail($"Expected {typeof(T).Name} but got {ex.GetType().Name}", message); }
            Fail($"Expected {typeof(T).Name} but nothing was thrown", message);
            return null;
        }
    }
}

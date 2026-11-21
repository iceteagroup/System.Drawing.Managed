// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Reflection;

namespace DrawingCorpus;

/// <summary>
/// Late-bound access to System.Drawing members that some builds lack (SDM 4.2 misses e.g. GraphicsPath.Warp,
/// Pen.CompoundArray, CustomLineCap). The cases compile in both flavours; on a build without the member the
/// call throws <see cref="MissingMemberException"/>, which the corpus records like any other exception.
/// </summary>
internal static class Dyn
{
	/// <summary>
	/// Gets the System.Drawing assembly the corpus runs against.
	/// </summary>
	public static Assembly Drawing => typeof(Bitmap).Assembly;

	/// <summary>
	/// Resolves a System.Drawing type by full name.
	/// </summary>
	/// <param name="fullName">The full name, e.g. <c>System.Drawing.Drawing2D.WarpMode</c>.</param>
	/// <returns>The type.</returns>
	/// <exception cref="TypeLoadException">The type does not exist in this build.</exception>
	public static Type Type(string fullName)
		=> Drawing.GetType(fullName)
			?? typeof(Color).Assembly.GetType(fullName)
			?? throw new TypeLoadException(fullName + " is missing from " + Drawing.GetName().Name);

	/// <summary>
	/// Returns an enum value by type and member name.
	/// </summary>
	/// <param name="typeName">The enum's full name.</param>
	/// <param name="name">The member name.</param>
	/// <returns>The boxed value.</returns>
	public static object Enum(string typeName, string name) => System.Enum.Parse(Type(typeName), name);

	/// <summary>
	/// Creates an instance of a System.Drawing type.
	/// </summary>
	/// <param name="typeName">The type's full name.</param>
	/// <param name="args">The constructor arguments.</param>
	/// <returns>The instance.</returns>
	public static object New(string typeName, params object?[] args)
	{
		Type type = Type(typeName);
		foreach (ConstructorInfo ctor in type.GetConstructors())
		{
			if (TryConvert(ctor.GetParameters(), args, out object?[] converted))
			{
				return ctor.Invoke(converted);
			}
		}

		throw new MissingMethodException(typeName, ".ctor/" + args.Length);
	}

	/// <summary>
	/// Gets a public static property or field of a System.Drawing type.
	/// </summary>
	/// <param name="typeName">The type's full name.</param>
	/// <param name="name">The member name.</param>
	/// <returns>The value.</returns>
	public static object? Static(string typeName, string name)
	{
		Type type = Type(typeName);
		PropertyInfo? property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
		if (property != null)
		{
			return property.GetValue(null);
		}

		FieldInfo field = type.GetField(name, BindingFlags.Public | BindingFlags.Static) ?? throw new MissingMemberException(typeName, name);
		return field.GetValue(null);
	}

	/// <summary>
	/// Calls a public static method of a System.Drawing type.
	/// </summary>
	/// <param name="type">The type.</param>
	/// <param name="name">The method name.</param>
	/// <param name="args">The arguments.</param>
	/// <returns>The result.</returns>
	public static object? CallStatic(Type type, string name, params object?[] args)
	{
		foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name == name))
		{
			if (TryConvert(method.GetParameters(), args, out object?[] converted))
			{
				try
				{
					return method.Invoke(null, converted);
				}
				catch (TargetInvocationException ex) when (ex.InnerException != null)
				{
					System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
				}
			}
		}

		throw new MissingMethodException(type.FullName, name + "/" + args.Length);
	}

	/// <summary>
	/// Creates an EncoderParameters object (late bound: missing from SDM 4.2).
	/// </summary>
	/// <param name="values">The encoder names (properties of System.Drawing.Imaging.Encoder) and values.</param>
	/// <returns>The EncoderParameters.</returns>
	public static object EncoderParameters(params (string Encoder, long Value)[] values)
	{
		object ps = New("System.Drawing.Imaging.EncoderParameters", values.Length);
		var array = (Array)Get(ps, "Param")!;
		for (int i = 0; i < values.Length; i++)
		{
			object encoder = Static("System.Drawing.Imaging.Encoder", values[i].Encoder)!;
			array.SetValue(New("System.Drawing.Imaging.EncoderParameter", encoder, values[i].Value), i);
		}

		return ps;
	}

	/// <summary>
	/// Calls a public instance method.
	/// </summary>
	/// <param name="target">The object.</param>
	/// <param name="name">The method name.</param>
	/// <param name="args">The arguments.</param>
	/// <returns>The result.</returns>
	public static object? Call(object target, string name, params object?[] args)
	{
		foreach (MethodInfo method in target.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(m => m.Name == name))
		{
			if (TryConvert(method.GetParameters(), args, out object?[] converted))
			{
				try
				{
					return method.Invoke(target, converted);
				}
				catch (TargetInvocationException ex) when (ex.InnerException != null)
				{
					System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
				}
			}
		}

		throw new MissingMethodException(target.GetType().FullName, name + "/" + args.Length);
	}

	/// <summary>
	/// Sets a public property (enums may be given by number or by a value of a same-named enum).
	/// </summary>
	/// <param name="target">The object.</param>
	/// <param name="name">The property name.</param>
	/// <param name="value">The value.</param>
	public static void Set(object target, string name, object? value)
	{
		PropertyInfo property = target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
			?? throw new MissingMemberException(target.GetType().FullName, name);
		if (!TryConvert(new[] { property.PropertyType }, value, out object? converted))
		{
			throw new ArgumentException("Cannot convert the value for " + name);
		}

		try
		{
			property.SetValue(target, converted);
		}
		catch (TargetInvocationException ex) when (ex.InnerException != null)
		{
			System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
		}
	}

	/// <summary>
	/// Gets a public property.
	/// </summary>
	/// <param name="target">The object.</param>
	/// <param name="name">The property name.</param>
	/// <returns>The value.</returns>
	public static object? Get(object target, string name)
	{
		PropertyInfo property = target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
			?? throw new MissingMemberException(target.GetType().FullName, name);
		try
		{
			return property.GetValue(target);
		}
		catch (TargetInvocationException ex) when (ex.InnerException != null)
		{
			System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
			return null;
		}
	}

	private static bool TryConvert(ParameterInfo[] parameters, object?[] args, out object?[] converted)
		=> TryConvert(parameters.Select(p => p.ParameterType).ToArray(), args, out converted);

	private static bool TryConvert(Type[] types, object?[] args, out object?[] converted)
	{
		converted = new object?[args.Length];
		if (types.Length != args.Length)
		{
			return false;
		}

		for (int i = 0; i < args.Length; i++)
		{
			if (!TryConvert(new[] { types[i] }, args[i], out object? value))
			{
				return false;
			}

			converted[i] = value;
		}

		return true;
	}

	private static bool TryConvert(Type[] type, object? arg, out object? value)
	{
		Type t = type[0];
		value = arg;
		if (arg == null)
		{
			return !t.IsValueType;
		}

		if (t.IsInstanceOfType(arg))
		{
			return true;
		}

		if (t.IsEnum && (arg is int || arg.GetType().IsEnum))
		{
			value = arg.GetType().IsEnum && System.Enum.IsDefined(t, arg.ToString()!) ? System.Enum.Parse(t, arg.ToString()!) : System.Enum.ToObject(t, Convert.ToInt32(arg, System.Globalization.CultureInfo.InvariantCulture));
			return true;
		}

		if (t == typeof(long) && arg is int)
		{
			value = Convert.ToInt64(arg, System.Globalization.CultureInfo.InvariantCulture);
			return true;
		}

		if (t == typeof(float) && arg is int or double)
		{
			value = Convert.ToSingle(arg, System.Globalization.CultureInfo.InvariantCulture);
			return true;
		}

		return false;
	}
}

// Copyright (c) Ice Tea Group LLC.

using System.Text;
using System.Text.RegularExpressions;

namespace System.Drawing.Gpu;

/// <summary>Changes the text of a shader for a kind of GPU.</summary>
internal static class GpuShaderText
{
	private static readonly Regex Vertex = new(@"@vertex\s+fn (\w+)\(@builtin\(vertex_index\) corner: u32, @builtin\(instance_index\) index: u32\) -> (\w+)");
	private static readonly Regex Fragment = new(@"@fragment\s+fn (\w+)\(v: (\w+)\) -> @location\(0\) vec4<f32>");
	private static readonly Regex Varying = new(@"@location\(\d+\)( @interpolate\(flat\))? (\w+): ([\w<>]+),");

	/// <summary>
	/// Makes the fragments work out what is the same for a whole instance from its index. An Apple GPU takes longer to hand
	/// such values from the vertices to every pixel than to read them from a buffer again: a large round gradient took more
	/// than twice as long. Others, such as those of AMD, hand them over for nothing.
	/// </summary>
	/// <param name="code">A shader with functions for vertices and fragments that have the same parameters as picture.wgsl.</param>
	/// <param name="keep">A structure whose few values are handed over.</param>
	public static string ReadInFragments(string code, string keep = "")
	{
		StringBuilder more = new();
		foreach (Match vertex in Vertex.Matches(code))
		{
			string from = vertex.Groups[1].Value, type = vertex.Groups[2].Value;
			if (type == keep)
			{
				continue;
			}

			// What changes from pixel to pixel is still interpolated.
			int start = code.IndexOf("struct " + type + " {", StringComparison.Ordinal);
			StringBuilder members = new(), give = new(), take = new();
			int count = 1;
			foreach (Match member in Varying.Matches(code.Substring(start, code.IndexOf('}', start) - start)))
			{
				if (!member.Groups[1].Success)
				{
					string name = member.Groups[2].Value;
					members.Append($" @location({count++}) {name}: {member.Groups[3].Value},");
					give.Append($" i.{name} = v.{name};");
					take.Append($" v.{name} = i.{name};");
				}
			}

			more.Append($@"
struct {type}Index {{ @builtin(position) position: vec4<f32>, @location(0) @interpolate(flat) index: u32,{members} }}
@vertex
fn {from}(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> {type}Index {{
	let v = {from}All(corner, index);
	var i: {type}Index;
	i.position = v.position;
	i.index = index;{give}
	return i;
}}
");
			foreach (Match fragment in Fragment.Matches(code))
			{
				string name = fragment.Groups[1].Value;
				if (fragment.Groups[2].Value == type)
				{
					more.Append($@"
@fragment
fn {name}(i: {type}Index) -> @location(0) vec4<f32> {{
	var v = {from}All(0u, i.index);
	v.position = i.position;{take}
	return {name}All(v);
}}
");
				}
			}
		}

		code = Vertex.Replace(code, m => m.Groups[2].Value == keep ? m.Value : $"fn {m.Groups[1].Value}All(corner: u32, index: u32) -> {m.Groups[2].Value}");
		code = Fragment.Replace(code, m => m.Groups[2].Value == keep ? m.Value : $"fn {m.Groups[1].Value}All(v: {m.Groups[2].Value}) -> vec4<f32>");
		return code + more;
	}
}

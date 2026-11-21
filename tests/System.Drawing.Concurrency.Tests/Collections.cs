// Copyright (c) Ice Tea Group LLC.

using Xunit;

namespace System.Drawing.Concurrency.Tests;

/// <summary>The pool tests check pool counters: they run alone, after the other tests.</summary>
[CollectionDefinition("Pools", DisableParallelization = true)]
public class PoolCollection
{
}

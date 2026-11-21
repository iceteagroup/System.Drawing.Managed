// Copyright (c) Ice Tea Group LLC.

// The backend and default controller factory are process-wide: the test classes run one after the other (the
// concurrency tests start their own threads).
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

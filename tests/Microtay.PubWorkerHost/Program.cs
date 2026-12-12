using Microtay.IO.Pub;

// Test-only switches to check how the parent handles a worker that crashes or hangs.
if (args.Contains("--crash")) Environment.FailFast("test crash");
if (args.Contains("--hang")) Thread.Sleep(Timeout.Infinite);
return PubWorker.Serve(Console.OpenStandardInput(), Console.OpenStandardOutput());

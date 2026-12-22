using Xunit;

// Headless 用例共享同一 Avalonia Application / UI 线程与主题资源；串行执行避免跨用例状态竞争。
[assembly: CollectionBehavior(DisableTestParallelization = true)]

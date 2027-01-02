#pragma warning disable SA1202 // helpers placed next to the tests that use them

using System;
using System.Linq;
using System.Threading.Tasks;

using Bet.Extensions.HealthChecks.ML;
using Bet.Extensions.ML.Prediction;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.ML;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.HealthChecks
{
    public class MachineLearningHealthCheckTests
    {
        private static IOptionsMonitor<MachineLearningHealthCheckOptions<In>> Monitor(string name, MachineLearningHealthCheckOptions<In> o)
        {
            var m = new Mock<IOptionsMonitor<MachineLearningHealthCheckOptions<In>>>();
            m.Setup(x => x.Get(name)).Returns(o);
            return m.Object;
        }

        [Fact]
        public void Ctor_Null_Args_Throw()
        {
            var model = Mock.Of<IModelPredictionEngine<In, Out>>();
            var mon = Mock.Of<IOptionsMonitor<MachineLearningHealthCheckOptions<In>>>();
            var log = Mock.Of<ILogger<MachineLearningHealthCheck<In, Out>>>();

            Assert.Throws<ArgumentNullException>(() => new MachineLearningHealthCheck<In, Out>(null!, mon, log));
            Assert.Throws<ArgumentNullException>(() => new MachineLearningHealthCheck<In, Out>(model, null!, log));
            Assert.Throws<ArgumentNullException>(() => new MachineLearningHealthCheck<In, Out>(model, mon, null!));
        }

        [Fact]
        public async Task Successful_Prediction_Is_Healthy_With_Serialized_Result()
        {
            var ml = new MLContext(1);
            var data = ml.Data.LoadFromEnumerable(new[] { new In { Value = 1 } });
            var transformer = ml.Transforms.CopyColumns("Score", "Value").Fit(data);
            var engine = ml.Model.CreatePredictionEngine<In, Out>(transformer);

            var model = new Mock<IModelPredictionEngine<In, Out>>();
            model.Setup(m => m.GetPredictionEngine("m")).Returns(engine);
            var check = new MachineLearningHealthCheck<In, Out>(
                model.Object,
                Monitor("ml", new MachineLearningHealthCheckOptions<In> { ModelName = "m", SampleData = new In { Value = 3 } }),
                Mock.Of<ILogger<MachineLearningHealthCheck<In, Out>>>());

            var result = await check.CheckHealthAsync(HealthTestHelpers.Context("ml"));

            Assert.Equal(HealthStatus.Healthy, result.Status);
            Assert.Equal("{\"Score\":3.0}", (string)result.Data["result"]);
            model.Verify(m => m.ReturnPredictionEngine("m", engine), Times.Once);
        }

        [Fact]
        public async Task Model_Failure_Returns_Failure_Status_With_Exception()
        {
            var model = new Mock<IModelPredictionEngine<In, Out>>();
            model.Setup(m => m.GetPredictionEngine(It.IsAny<string>())).Throws(new InvalidOperationException("no model"));
            var check = new MachineLearningHealthCheck<In, Out>(
                model.Object,
                Monitor("ml", new MachineLearningHealthCheckOptions<In> { ModelName = "m" }),
                Mock.Of<ILogger<MachineLearningHealthCheck<In, Out>>>());

            var result = await check.CheckHealthAsync(HealthTestHelpers.Context("ml", HealthStatus.Degraded));

            Assert.Equal(HealthStatus.Degraded, result.Status);
            Assert.Equal("no model", result.Exception!.Message);
        }

        [Fact]
        public void Builder_Registers_Check_With_Tag_And_Configured_Options()
        {
            var services = new ServiceCollection();
            services.AddHealthChecks().AddMachineLearningModelCheck<In, Out>("ml", o => o.ModelName = "abc");
            using var sp = services.BuildServiceProvider();

            var reg = sp.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations.Single();
            Assert.Equal(HealthStatus.Unhealthy, reg.FailureStatus);
            Assert.Contains("machine_learning", reg.Tags);
            Assert.Equal("abc", sp.GetRequiredService<IOptionsMonitor<MachineLearningHealthCheckOptions<In>>>().Get("ml").ModelName);
        }

        [Fact]
        public void Builder_Respects_Custom_Tags_And_Status()
        {
            var services = new ServiceCollection();
            services.AddHealthChecks().AddMachineLearningModelCheck<In, Out>("ml", null, HealthStatus.Degraded, new[] { "x" });
            using var sp = services.BuildServiceProvider();

            var reg = sp.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations.Single();
            Assert.Equal(HealthStatus.Degraded, reg.FailureStatus);
            Assert.Equal(new[] { "x" }, reg.Tags.ToArray());
        }

        public class In
        {
            public float Value { get; set; }
        }

        public class Out
        {
            public float Score { get; set; }
        }
    }
}

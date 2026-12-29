using System;

using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Bet.Extensions.UnitTest.DIFactory
{
    public class FactoryBehaviorTests
    {
        [Fact]
        public void TransientFactory_Create_Returns_New_Registered_Implementation_Each_Time()
        {
            var sp = new ServiceCollection().AddTransientFactory<IProcess, ProcessB>().BuildServiceProvider();

            var factory = sp.GetRequiredService<IFactory<IProcess>>();
            var a = factory.Create();
            var b = factory.Create();

            Assert.IsType<ProcessB>(a);
            Assert.NotSame(a, b);
            Assert.IsType<ProcessB>(sp.GetRequiredService<Func<IProcess>>()());
        }

        [Fact]
        public void TransientFactory_Duplicate_Registration_Message_Names_Existing_Implementation()
        {
            var services = new ServiceCollection().AddTransientFactory<IProcess, ProcessB>();

            var ex = Assert.Throws<ArgumentException>(() => services.AddTransientFactory<IProcess, ProcessA>());

            Assert.Contains(typeof(ProcessB).FullName, ex.Message);
        }

        [Fact]
        public void KeyFactory_Create_Resolves_By_Key()
        {
            var sp = new ServiceCollection()
                .AddTransientKeyFactory<IProcess, FactoryTests.ProcessKey>(
                    (p, key) => key == FactoryTests.ProcessKey.A ? p.GetRequiredService<ProcessA>() : p.GetRequiredService<ProcessB>(),
                    typeof(ProcessA),
                    typeof(ProcessB))
                .BuildServiceProvider();

            var factory = sp.GetRequiredService<IKeyFactory<FactoryTests.ProcessKey, IProcess>>();

            Assert.IsType<ProcessA>(factory.Create(FactoryTests.ProcessKey.A));
            Assert.IsType<ProcessB>(factory.Create(FactoryTests.ProcessKey.B));
        }

        [Fact]
        public void KeyFactory_Selector_Exception_Propagates()
        {
            var sp = new ServiceCollection()
                .AddTransientKeyFactory<IProcess, int>((p, key) => throw new InvalidOperationException("bad key " + key))
                .BuildServiceProvider();

            var ex = Assert.Throws<InvalidOperationException>(() => sp.GetRequiredService<IKeyFactory<int, IProcess>>().Create(7));

            Assert.Equal("bad key 7", ex.Message);
        }
    }
}

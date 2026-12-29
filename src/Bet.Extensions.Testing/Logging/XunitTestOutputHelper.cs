using System;
using System.Text;

using Xunit;

namespace Bet.Extensions.Testing.Logging
{
    public class XunitTestOutputHelper : ITestOutputHelper
    {
        private readonly StringBuilder _output = new StringBuilder();

        public bool Throw { get; set; }

        public string Output => _output.ToString();

        public void Write(string message)
        {
            ThrowIfRequested();
            _output.Append(message);
        }

        public void Write(string format, params object[] args)
        {
            ThrowIfRequested();
            _output.Append(string.Format(format, args));
        }

        public void WriteLine(string message)
        {
            ThrowIfRequested();
            _output.AppendLine(message);
        }

        public void WriteLine(string format, params object[] args)
        {
            ThrowIfRequested();
            _output.AppendLine(string.Format(format, args));
        }

        private void ThrowIfRequested()
        {
            if (Throw)
            {
                throw new Exception("Bam!");
            }
        }
    }
}

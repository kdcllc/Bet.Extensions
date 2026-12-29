using System;

using Azure.Storage.Queues.Models;

using Newtonsoft.Json;

namespace Bet.Extensions.AzureStorage
{
    public static class QueueMessageExtensions
    {
        /// <summary>
        /// Converts <see cref="QueueMessage"/> to a generic type.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="message"></param>
        /// <returns></returns>
        public static T Convert<T>(this QueueMessage message)
        {
            if (message == null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            return JsonConvert.DeserializeObject<T>(message.Body.ToString())!;
        }

        /// <summary>
        /// Converts <see cref="PeekedMessage"/> to a generic type.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="message"></param>
        /// <returns></returns>
        public static T Convert<T>(this PeekedMessage message)
        {
            if (message == null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            return JsonConvert.DeserializeObject<T>(message.Body.ToString())!;
        }

        /// <summary>
        /// Converts <see cref="BinaryData"/> (json) to a generic type.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="message"></param>
        /// <returns></returns>
        public static T Convert<T>(this BinaryData message)
        {
            if (message == null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            return JsonConvert.DeserializeObject<T>(message.ToString())!;
        }

        /// <summary>
        /// Converts generic type to <see cref="BinaryData"/> (json) that can be sent to the queue.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="data"></param>
        /// <returns></returns>
        public static BinaryData Convert<T>(this T data)
        {
            return BinaryData.FromString(JsonConvert.SerializeObject(data));
        }
    }
}

using System;
using Unity.Netcode;

public static class NetworkSerializeExtensions
{
	public static void SerializeNullable<T> ( this BufferSerializer<T> _serializer, ref string _value ) where T : IReaderWriter
	{
		if (SerializePresence(_serializer, _value != null))
			_serializer.SerializeValue(ref _value);
		else
			_value = null;
	}

	public static void SerializeNullable<T, TValue> ( this BufferSerializer<T> _serializer, ref TValue[] _values )
		where T : IReaderWriter where TValue : unmanaged, IComparable, IConvertible, IComparable<TValue>, IEquatable<TValue>
	{
		if (SerializePresence(_serializer, _values != null))
			_serializer.SerializeValue(ref _values);
		else
			_values = null;
	}

	public static void SerializeNullableObject<T, TValue> ( this BufferSerializer<T> _serializer, ref TValue _value )
		where T : IReaderWriter where TValue : class, INetworkSerializable, new()
	{
		if (!SerializePresence(_serializer, _value != null))
		{
			_value = null;
			return;
		}

		if (_serializer.IsReader)
			_value = new TValue();
		_value.NetworkSerialize(_serializer);
	}

	public static void SerializeNullableObjects<T, TValue> ( this BufferSerializer<T> _serializer, ref TValue[] _values )
		where T : IReaderWriter where TValue : INetworkSerializable, new()
	{
		if (SerializePresence(_serializer, _values != null))
			_serializer.SerializeValue(ref _values);
		else
			_values = null;
	}

	private static bool SerializePresence<T> ( BufferSerializer<T> _serializer, bool _isPresent ) where T : IReaderWriter
	{
		_serializer.SerializeValue(ref _isPresent);
		return _isPresent;
	}
}

#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

/// <summary>
/// IPayload over a Newtonsoft JToken, plus the JSON writing of module payloads ( Unity has no
/// System.Text.Json ). Same behavior as SyncModulesCs_Client Harness/JsonPayload.cs:
/// getters are lenient as JS destructuring, a missing or mistyped property gives the default
/// ( 0, false, null, an empty payload ) instead of throwing.
/// </summary>
public class JsonPayload : IPayload
{
	private readonly JToken? _token;

	/// <summary>Settings to write payloads as JS JSON.stringify does: NaN and infinities become null.</summary>
	public static readonly JsonSerializerSettings WriteSettings = new ( )
	{
		Converters = { new JsDoubleConverter( ), new JsonPayloadConverter( ) },
		DateParseHandling = DateParseHandling.None,
	};

	private static readonly JsonSerializerSettings ReadSettings = new ( )
	{
		DateParseHandling = DateParseHandling.None,
		FloatParseHandling = FloatParseHandling.Double,
	};

	/// <param name="token">any JSON token; only objects have properties</param>
	public JsonPayload ( JToken? token )
	{
		_token = token;
	}

	/// <param name="json">JSON text</param>
	/// <exception cref="JsonException">invalid JSON</exception>
	public static JsonPayload Parse ( string json )
	{
		return new JsonPayload( JsonConvert.DeserializeObject<JToken>( json, ReadSettings ) );
	}

	/// <returns>JSON text of a payload, as JSON.stringify</returns>
	public static string ToJson ( object? value )
	{
		return JsonConvert.SerializeObject( value, Formatting.None, WriteSettings );
	}

	/// <summary>The wrapped token, null for an empty payload.</summary>
	public JToken? Token => _token;

	private bool TryGet ( string property, out JToken value )
	{
		value = JValue.CreateNull( );
		if ( _token is not JObject obj || !obj.TryGetValue( property, out var found ) || found == null )
			return false;
		value = found;
		return true;
	}

	public string? GetString ( string property )
	{
		if ( !TryGet( property, out var value ) )
			return null;
		return value.Type switch
		{
			JTokenType.String => value.Value<string>( ),
			JTokenType.Null   => null,
			JTokenType.Guid   => value.ToString( ),
			_                 => value.ToString( Formatting.None )
		};
	}

	public double GetDouble ( string property )
	{
		return TryGet( property, out var value ) ? ToDouble( value ) ?? 0 : 0;
	}

	public bool GetBool ( string property )
	{
		return TryGet( property, out var value ) && value.Type == JTokenType.Boolean && value.Value<bool>( );
	}

	public double[]? GetDoubleArray ( string property )
	{
		if ( !TryGet( property, out var value ) || value is not JArray array )
			return null;
		return array.Select( v => ToDouble( v ) ?? 0 ).ToArray( );
	}

	public double[][]? GetDoubleArrayArray ( string property )
	{
		if ( !TryGet( property, out var value ) || value is not JArray array )
			return null;
		return array
			.Select( row => row is JArray r ? r.Select( v => ToDouble( v ) ?? 0 ).ToArray( ) : Array.Empty<double>( ) )
			.ToArray( );
	}

	public string[]? GetStringArray ( string property )
	{
		if ( !TryGet( property, out var value ) || value is not JArray array )
			return null;
		return array
			.Select( v => v.Type == JTokenType.String ? v.Value<string>( )! : v.ToString( Formatting.None ) )
			.ToArray( );
	}

	public Guid GetGuid ( string property )
	{
		return Guid.TryParse( GetString( property ), out var guid ) ? guid : Guid.Empty;
	}

	public bool HasProperty ( string property )
	{
		return TryGet( property, out _ );
	}

	public bool IsNull ( string property )
	{
		return !TryGet( property, out var value ) || value.Type == JTokenType.Null;
	}

	public string[] GetKeys ( )
	{
		return _token is JObject obj ? obj.Properties( ).Select( p => p.Name ).ToArray( ) : Array.Empty<string>( );
	}

	public IPayload GetPayload ( string property )
	{
		return TryGet( property, out var value ) ? new JsonPayload( value ) : new JsonPayload( null );
	}

	public IPayload?[] GetArray ( string property )
	{
		if ( !TryGet( property, out var value ) || value is not JArray array )
			return Array.Empty<IPayload?>( );
		return array
			.Select( v => v.Type == JTokenType.Null ? null : ( IPayload? ) new JsonPayload( v ) )
			.ToArray( );
	}

	public object? GetValue ( string property )
	{
		return TryGet( property, out var value ) ? ToPlain( value ) : null;
	}

	/// <returns>plain value: double, string, bool, null, List&lt;object?&gt; or JsonPayload for objects</returns>
	public static object? ToPlain ( JToken value )
	{
		return value.Type switch
		{
			JTokenType.Integer => value.Value<double>( ),
			JTokenType.Float   => value.Value<double>( ),
			JTokenType.String  => value.Value<string>( ),
			JTokenType.Boolean => value.Value<bool>( ),
			JTokenType.Array   => value.Select( ToPlain ).ToList( ),
			JTokenType.Object  => new JsonPayload( value ),
			JTokenType.Guid    => value.ToString( ),
			_                  => null
		};
	}

	private static double? ToDouble ( JToken value )
	{
		return value.Type switch
		{
			JTokenType.Integer => value.Value<double>( ),
			JTokenType.Float   => value.Value<double>( ),
			JTokenType.Boolean => value.Value<bool>( ) ? 1 : 0,
			JTokenType.String  => double.TryParse( value.Value<string>( ), NumberStyles.Float, CultureInfo.InvariantCulture, out var d ) ? d : null,
			_                  => null
		};
	}

	/// <summary>Writes the wrapped JSON as is ( payloads kept in sends or states ).</summary>
	public override string ToString ( ) => _token == null ? "{}" : _token.ToString( Formatting.None );

	/// <summary>double and float as JSON.stringify: NaN and infinities are null.</summary>
	private sealed class JsDoubleConverter : JsonConverter
	{
		public override bool CanConvert ( Type objectType ) => objectType == typeof( double ) || objectType == typeof( float );

		public override bool CanRead => false;

		public override object? ReadJson ( JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer )
			=> throw new NotSupportedException( );

		public override void WriteJson ( JsonWriter writer, object? value, JsonSerializer serializer )
		{
			double number = value is float f ? f : value is double d ? d : double.NaN;
			if ( double.IsNaN( number ) || double.IsInfinity( number ) )
				writer.WriteNull( );
			else if ( value is float single )
				writer.WriteValue( single );
			else
				writer.WriteValue( number );
		}
	}
}

/// <summary>Writes a JsonPayload as its JSON ( a received payload stored in a module state ).</summary>
public sealed class JsonPayloadConverter : JsonConverter<JsonPayload>
{
	public override JsonPayload ReadJson ( JsonReader reader, Type objectType, JsonPayload? existingValue, bool hasExistingValue, JsonSerializer serializer )
	{
		return new JsonPayload( JToken.ReadFrom( reader ) );
	}

	public override void WriteJson ( JsonWriter writer, JsonPayload? value, JsonSerializer serializer )
	{
		if ( value?.Token == null )
		{
			writer.WriteStartObject( );
			writer.WriteEndObject( );
		}
		else
			value.Token.WriteTo( writer );
	}
}

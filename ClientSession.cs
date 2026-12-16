#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>Callbacks of the instances of a ClientSession.</summary>
public class InstanceCallbacks
{
	/// <summary>function( instancesList ): instances on the server</summary>
	public Action<string[]>? OnInstancesList;

	/// <summary>function( instanceUUID ): joined instance, null when none</summary>
	public Action<string?>? OnInstanceChange;
}

/// <summary>
/// Client of SyncModules_Server: the modules and the instance they are shared in. Port of
/// ClientSession.js. No rendering: usable by headless apps.
///
/// Owned modules ( created here, like the camera ) belong to this client: they are sent when joining an
/// instance, removed from it when leaving, and sent again if another peer removes them.
/// Modules of the other peers are only kept while in the instance.
///
/// Network events are handed out by Poll: call it once per frame from the main thread ( Stage does ).
/// </summary>
public class ClientSession
{
	private static class Scopes
	{
		public const string SYSTEM   = "SYSTEM";
		public const string INSTANCE = "INSTANCE";
		public const string MODULE   = "MODULE";
	}

	private static class InstanceCommands
	{
		public const string INSTANCE_LIST   = "INSTANCE_LIST";
		public const string INSTANCE_ADD    = "INSTANCE_ADD";
		public const string INSTANCE_REMOVE = "INSTANCE_REMOVE";
		public const string INSTANCE_JOIN   = "INSTANCE_JOIN";
		public const string INSTANCE_LEAVE  = "INSTANCE_LEAVE";
		public const string INSTANCE_CLEAR  = "INSTANCE_CLEAR";
		public const string OWNERSHIP       = "OWNERSHIP"; /// declare the ownership of a module
	}

	/// always exists on the server, joined on connection
	public const string DEFAULT_INSTANCE_UUID = "00000000-0000-0000-0000-000000000000";

	private readonly string _UUID = Guid.NewGuid( ).ToString( );
	private readonly ClientNetwork _clientNetwork = new ( );
	private readonly ModulesRegistry _modulesRegistry;
	private readonly HashSet<Guid> _modulesOwned = new ( );
	private readonly Action<string> _sendFn;

	private string? _instanceUUID; /// joined instance
	private string _preferredInstanceUUID = DEFAULT_INSTANCE_UUID; /// joined on connection
	private bool _joinOnList; /// join on the first INSTANCE_LIST after connection
	private string[] _instancesList = Array.Empty<string>( );
	private InstanceCallbacks _instanceCallbacks = new ( );

	public ClientSession ( )
	{
		_sendFn = _clientNetwork.Send;

		_modulesRegistry = new ModulesRegistry( payload => SendModulePayload( payload ) );

		/// a removed module is not owned anymore
		_modulesRegistry.SetOnChange( ModulesRegistry.Commands.removeModule,
			( object data ) => _modulesOwned.Remove( ViewCore.UUIDOf( data ) )
		);

		_clientNetwork.SetCallbacks(
			onOpen: ( ) =>
			{
				Debug.Log( "ClientNetwork - connected" );
				_joinOnList = true;
				_sendFn( JsonPayload.ToJson( new { UUID = _UUID } ) );
				/// the server answers with INSTANCE_LIST, the preferred instance is joined then
			},
			onClose: ( status, description ) =>
			{
				if ( status != null )
					Debug.Log( $"ClientNetwork - closed, code={status}, reason={description}" );
				else
					Debug.LogWarning( $"ClientNetwork - connection closed unexpectedly. {description}" );
				SetInstance( null );
				SetInstancesList( Array.Empty<string>( ) );
			},
			onError: error => Debug.LogWarning( $"ClientNetwork - WebSocket error: {error.Message}" ),
			onMessage: message => OnMessage( message )
		);
	}

	/// <param name="url">ws:// or wss://, without port</param>
	/// <param name="port">server port</param>
	public void Connect ( string url = "ws://localhost", string port = "3000" )
	{
		Debug.Log( $"ClientNetwork - connect ( {url}:{port} )" );
		if ( !int.TryParse( port, out int portNumber ) )
		{
			Debug.LogWarning( $"ClientSession - invalid port {port}" );
			return;
		}
		_clientNetwork.Connect( url, portNumber );
	}

	public void Disconnect ( )
	{
		_clientNetwork.Disconnect( );
	}

	/// <summary>Hands the network events to the session, on the caller's thread. Once per frame.</summary>
	public void Poll ( )
	{
		_clientNetwork.Poll( );
	}

	/// Debug
	public ClientNetwork ClientNetwork => _clientNetwork;

	public ModulesRegistry ModulesRegistry => _modulesRegistry;

	public string UUID => _UUID;

	/// <summary>Joined instance, null when none.</summary>
	public string? InstanceUUID => _instanceUUID;

	/// <summary>Instances on the server.</summary>
	public string[] InstancesList => _instancesList.ToArray( );

	/// <summary>true while connected to the server.</summary>
	public bool Connected => _clientNetwork.Connected;

	/// <param name="callbacks">instance callbacks</param>
	public void SetInstanceCallbacks ( InstanceCallbacks callbacks )
	{
		_instanceCallbacks = callbacks;
	}

	/// <param name="type">module type</param>
	/// <param name="sync">sends the creation</param>
	/// <param name="own">owned by this client</param>
	/// <returns>module, null if the type is unknown</returns>
	public ModuleCore? AddModule ( string type, bool sync = false, bool own = false )
	{
		Guid UUID = Guid.NewGuid( );
		var module = _modulesRegistry.AddModule( type, UUID, sync );

		if ( module != null && own )
			_modulesOwned.Add( UUID );

		return module;
	}

	/// <inheritdoc cref="AddModule(string, bool, bool)"/>
	public T? AddModule<T> ( string type, bool sync = false, bool own = false ) where T : ModuleCore
	{
		return AddModule( type, sync, own ) as T;
	}

	/// <param name="moduleUUID">module UUID</param>
	/// <param name="sync">sends the removal</param>
	public void RemoveModule ( Guid moduleUUID, bool sync = false )
	{
		_modulesOwned.Remove( moduleUUID );
		_modulesRegistry.RemoveModule( moduleUUID, sync );
	}

	/// <param name="moduleUUID">module UUID</param>
	/// <returns>module, null if unknown</returns>
	public ModuleCore? GetModule ( Guid moduleUUID )
	{
		return _modulesRegistry.GetModule( moduleUUID );
	}

	/// <param name="moduleUUID">module UUID</param>
	/// <returns>true if owned by this client</returns>
	public bool IsOwned ( Guid moduleUUID )
	{
		return _modulesOwned.Contains( moduleUUID );
	}

	/// <summary>Removes the owned modules from the instance ( application quit ).</summary>
	public void BeforeUnload ( )
	{
		foreach ( Guid moduleUUID in _modulesOwned.ToArray( ) )
			RemoveModule( moduleUUID, true );
	}

	/// <summary>Joins an instance, leaving the current one. Joined on connection if not connected.</summary>
	/// <param name="instanceUUID">instance UUID</param>
	public void JoinInstance ( string instanceUUID )
	{
		_preferredInstanceUUID = instanceUUID;
		if ( !_clientNetwork.Connected || instanceUUID == _instanceUUID )
			return;

		LeaveInstance( );

		SendSystem( InstanceCommands.INSTANCE_JOIN, new { instanceUUID, userUUID = _UUID } );
		SetInstance( instanceUUID );

		/// the server sends the instance state, this client sends its own modules
		foreach ( object state in BufferizeRegistryState( ) )
			SendModulePayload( state );
	}

	/// <summary>Leaves the current instance: owned modules are removed from it, the others are dropped here.</summary>
	public void LeaveInstance ( )
	{
		string? instanceUUID = _instanceUUID;
		if ( instanceUUID == null )
			return;

		foreach ( Guid UUID in _modulesOwned )
			SendModulePayload( _modulesRegistry.Encode( ModulesRegistry.Commands.removeModule, new { UUID } ) );
		SendSystem( InstanceCommands.INSTANCE_LEAVE, new { instanceUUID, userUUID = _UUID } );
		SetInstance( null );
	}

	/// <param name="instanceUUID">random if null</param>
	/// <returns>instanceUUID</returns>
	public string AddInstance ( string? instanceUUID = null )
	{
		instanceUUID ??= Guid.NewGuid( ).ToString( );
		SendSystem( InstanceCommands.INSTANCE_ADD, new { instanceUUID } );
		return instanceUUID;
	}

	/// <summary>Removes an instance from the server, its users leave it.</summary>
	public void RemoveInstance ( string instanceUUID )
	{
		SendSystem( InstanceCommands.INSTANCE_REMOVE, new { instanceUUID } );
	}

	/// <summary>Removes every module of an instance. Owned modules of connected peers come back.</summary>
	/// <param name="instanceUUID">joined instance if null</param>
	public void ClearInstance ( string? instanceUUID = null )
	{
		instanceUUID ??= _instanceUUID;
		if ( instanceUUID == null )
			return;

		SendSystem( InstanceCommands.INSTANCE_CLEAR, new { instanceUUID } );
	}

	/// <returns>JSON message</returns>
	private string CreateMessage ( string scope, object payload )
	{
		return JsonPayload.ToJson( new
		{
			scope,
			senderUUID = _UUID,
			payload,
		} );
	}

	private void SendSystem ( string command, object data )
	{
		_sendFn( CreateMessage( Scopes.SYSTEM, new { command, data } ) );
	}

	/// <summary>Module payloads only reach the server while in an instance.</summary>
	private void SendModulePayload ( object payload )
	{
		if ( _instanceUUID == null )
			return;

		_sendFn( CreateMessage( Scopes.MODULE, payload ) );
	}

	private void OnMessage ( string message )
	{
		JsonPayload messageData;
		try
		{
			messageData = JsonPayload.Parse( message );
		}
		catch ( Exception )
		{
			Debug.LogWarning( "ClientSession - message is not JSON, ignored" );
			return;
		}

		string? scope = messageData.GetString( "scope" );
		IPayload payload = messageData.GetPayload( "payload" );
		switch ( scope )
		{
			case Scopes.SYSTEM:
				OnSystemMessage( payload );
				break;
			case Scopes.MODULE:
				OnModuleMessage( payload );
				break;
		}
	}

	private void OnSystemMessage ( IPayload payload )
	{
		string? command = payload.GetString( "command" );

		if ( command == InstanceCommands.INSTANCE_LIST )
		{
			/// older servers send the bare list on connection
			string[] instancesList = payload.GetStringArray( "data" )
				?? payload.GetPayload( "data" ).GetStringArray( "instancesList" )
				?? Array.Empty<string>( );
			SetInstancesList( instancesList );
		}
	}

	private void OnModuleMessage ( IPayload payload )
	{
		Guid moduleUUID = payload.GetGuid( "moduleUUID" );
		string? command = payload.GetString( "command" );
		var registry = _modulesRegistry;

		/// owned modules stay: removed by another peer or a clear, they are sent again
		if ( moduleUUID == registry.UUID && command == ModulesRegistry.Commands.removeModule )
		{
			Guid UUID = payload.GetPayload( "data" ).GetGuid( "UUID" );
			if ( _modulesOwned.Contains( UUID ) )
			{
				AnnounceModule( registry.GetModule( UUID ) );
				return;
			}
		}

		if ( !payload.HasProperty( "moduleUUID" ) )
			return;
		registry.GetModule( moduleUUID )?.Input( payload );
	}

	/// <summary>Sends ADD_MODULE and the state of a module.</summary>
	private void AnnounceModule ( ModuleCore? module )
	{
		if ( module == null )
			return;

		var registry = _modulesRegistry;
		SendModulePayload( registry.Encode( ModulesRegistry.Commands.addModule, new { type = module.Type, UUID = module.UUID } ) );
		SendModulePayload( module.OutputState( ) );
	}

	private void SetInstancesList ( string[] instancesList )
	{
		_instancesList = instancesList.ToArray( );
		_instanceCallbacks.OnInstancesList?.Invoke( InstancesList );

		/// the joined instance was removed
		if ( _instanceUUID != null && !instancesList.Contains( _instanceUUID ) )
			SetInstance( null );

		/// first list after connection: join the preferred instance, or the default one
		if ( _joinOnList && _clientNetwork.Connected )
		{
			_joinOnList = false;
			string instanceUUID = instancesList.Contains( _preferredInstanceUUID ) ? _preferredInstanceUUID : DEFAULT_INSTANCE_UUID;
			if ( instancesList.Contains( instanceUUID ) )
				JoinInstance( instanceUUID );
		}
	}

	/// <summary>Sets the joined instance; leaving one drops the modules of the other peers.</summary>
	private void SetInstance ( string? instanceUUID )
	{
		if ( instanceUUID == _instanceUUID )
			return;

		if ( _instanceUUID != null )
			DropPeerModules( );

		_instanceUUID = instanceUUID;
		_instanceCallbacks.OnInstanceChange?.Invoke( instanceUUID );
	}

	/// <summary>Removes, here only, every module this client does not own.</summary>
	private void DropPeerModules ( )
	{
		var registry = _modulesRegistry;
		foreach ( Guid UUID in registry.ModulesList )
		{
			if ( UUID != registry.UUID && !_modulesOwned.Contains( UUID ) )
				registry.RemoveModule( UUID );
		}
	}

	/// <returns>SET_STATE payloads of the registry and of every module, sent when joining</returns>
	private List<object> BufferizeRegistryState ( )
	{
		var stateBuffer = new List<object>( );
		foreach ( var module in _modulesRegistry.Modules.Values.ToArray( ) )
			stateBuffer.Add( module.OutputState( ) );
		return stateBuffer;
	}
}

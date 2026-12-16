#nullable enable
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// WebSocket connection to SyncModules_Server. Port of SyncModulesApp ClientNetwork.js ( from SyncModulesCs_Client ).
///
/// The socket runs on background tasks. Events ( open, close, error, message ) are queued and
/// only handed to the callbacks by <see cref="Poll"/>, on the caller's thread: call it from the
/// main loop ( Unity Update, Godot _Process ) so modules are only touched there.
/// </summary>
public class ClientNetwork
{
	private ClientWebSocket? _socket;
	private CancellationTokenSource? _cancel;
	private readonly SemaphoreSlim _sendLock = new ( 1, 1 );
	private readonly ConcurrentQueue<Action> _events = new ( );

	private Action? _onOpen;
	private Action<WebSocketCloseStatus?, string?>? _onClose;
	private Action<Exception>? _onError;
	private Action<string>? _onMessage;

	/// <summary>true while the socket is open</summary>
	public bool Connected => _socket?.State == WebSocketState.Open;

	/// <param name="onOpen">function( )</param>
	/// <param name="onClose">function( status, description )</param>
	/// <param name="onError">function( exception )</param>
	/// <param name="onMessage">function( text )</param>
	public void SetCallbacks ( Action? onOpen = null, Action<WebSocketCloseStatus?, string?>? onClose = null,
		Action<Exception>? onError = null, Action<string>? onMessage = null )
	{
		_onOpen    = onOpen;
		_onClose   = onClose;
		_onError   = onError;
		_onMessage = onMessage;
	}

	/// <summary>Opens a connection, closing the current one.</summary>
	/// <param name="url">ws:// or wss://, without port</param>
	/// <param name="port">server port</param>
	public void Connect ( string url = "ws://localhost", int port = 3000 )
	{
		Disconnect( );

		var socket = new ClientWebSocket( );
		var cancel = new CancellationTokenSource( );
		_socket = socket;
		_cancel = cancel;

		Task.Run( ( ) => Run( socket, new Uri( $"{url}:{port}" ), cancel.Token ) );
	}

	/// <summary>Closes the connection. Queued events are still handed out by Poll.</summary>
	public void Disconnect ( )
	{
		var socket = _socket;
		var cancel = _cancel;
		_socket = null;
		_cancel = null;
		if ( socket == null )
			return;

		try
		{
			if ( socket.State == WebSocketState.Open )
				socket.CloseOutputAsync( WebSocketCloseStatus.NormalClosure, "", CancellationToken.None ).Wait( 1000 );
		}
		catch ( Exception )
		{
		}
		cancel?.Cancel( );
	}

	/// <summary>Sends a text message. Dropped when not connected.</summary>
	/// <param name="message">JSON text</param>
	public void Send ( string message )
	{
		var socket = _socket;
		if ( socket == null || socket.State != WebSocketState.Open )
			return;

		byte[] bytes = Encoding.UTF8.GetBytes( message );
		/// one send at a time on a ClientWebSocket, in call order
		_sendLock.Wait( );
		try
		{
			socket.SendAsync( bytes, WebSocketMessageType.Text, true, CancellationToken.None ).GetAwaiter( ).GetResult( );
		}
		catch ( Exception error )
		{
			_events.Enqueue( ( ) => _onError?.Invoke( error ) );
		}
		finally
		{
			_sendLock.Release( );
		}
	}

	/// <summary>Hands the queued events to the callbacks, on the caller's thread.</summary>
	public void Poll ( )
	{
		while ( _events.TryDequeue( out var handle ) )
			handle( );
	}

	private async Task Run ( ClientWebSocket socket, Uri uri, CancellationToken cancel )
	{
		try
		{
			await socket.ConnectAsync( uri, cancel );
		}
		catch ( Exception error )
		{
			_events.Enqueue( ( ) => _onError?.Invoke( error ) );
			_events.Enqueue( ( ) => _onClose?.Invoke( null, error.Message ) );
			return;
		}
		_events.Enqueue( ( ) => _onOpen?.Invoke( ) );

		var buffer = new byte[ 1 << 16 ];
		var message = new MemoryStream( );
		try
		{
			while ( socket.State == WebSocketState.Open )
			{
				WebSocketReceiveResult result = await socket.ReceiveAsync( buffer, cancel );
				if ( result.MessageType == WebSocketMessageType.Close )
					break;

				message.Write( buffer, 0, result.Count );
				if ( !result.EndOfMessage )
					continue;

				string text = Encoding.UTF8.GetString( message.ToArray( ) );
				message.SetLength( 0 );
				_events.Enqueue( ( ) => _onMessage?.Invoke( text ) );
			}
		}
		catch ( OperationCanceledException )
		{
		}
		catch ( Exception error )
		{
			_events.Enqueue( ( ) => _onError?.Invoke( error ) );
		}

		var status = socket.CloseStatus;
		var description = socket.CloseStatusDescription;
		_events.Enqueue( ( ) => _onClose?.Invoke( status, description ) );
		socket.Dispose( );
	}
}

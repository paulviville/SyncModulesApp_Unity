#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Context of an App: the session always, the stage and the input for a rendered app.</summary>
public class AppContext
{
	public ClientSession Session;
	public Stage? Stage;
	public InputRouter? Input;

	public AppContext ( ClientSession session, Stage? stage = null, InputRouter? input = null )
	{
		Session = session;
		Stage   = stage;
		Input   = input;
	}
}

/// <summary>
/// Base class of the applications: the logic using the modules. Port of App.js. Extend it,
/// override Start, Update and Dispose ( calling base ).
///
/// An app talks to the session ( modules ), asks the stage ( views, picking ) and listens to the input
/// intents: never to a device nor to the network.
/// With a stage, Update runs each frame after the input. Without, call Tick from a loop of your own.
/// </summary>
public class App
{
	private readonly ClientSession _session;
	private readonly Stage? _stage;
	private readonly InputRouter? _input;
	private readonly List<Action> _disposers = new ( );
	private bool _running;

	/// <param name="context">session, stage and input</param>
	public App ( AppContext context )
	{
		_session = context.Session;
		_stage   = context.Stage;
		_input   = context.Input;
	}

	public ClientSession Session => _session;

	public Stage? Stage => _stage;

	public InputRouter? Input => _input;

	public bool Running => _running;

	/// <summary>Starts the updates. Extend to set up the app, calling base.Start( ).</summary>
	public virtual void Start ( )
	{
		if ( _running )
			return;
		_running = true;

		if ( _stage != null )
			Track( _stage.AddFrameCallback( time => Update( time ) ) );
	}

	/// <summary>Updates a headless app ( no stage ): call it at your own rate.</summary>
	/// <param name="time">ms</param>
	public void Tick ( double time )
	{
		if ( _running && _stage == null )
			Update( time );
	}

	/// <summary>Called once per frame. Override.</summary>
	/// <param name="time">ms</param>
	public virtual void Update ( double time ) { }

	/// <summary>Stops the updates and calls every tracked unsubscribe. Extend to clean up, calling base.Dispose( ).</summary>
	public virtual void Dispose ( )
	{
		var disposers = _disposers.ToArray( );
		_disposers.Clear( );
		Array.Reverse( disposers );
		foreach ( var dispose in disposers )
			dispose( );
		_running = false;
	}

	/// <summary>Keeps an unsubscribe ( module SetOnChange, input On*, ... ), called by Dispose.</summary>
	/// <returns>dispose</returns>
	public Action Track ( Action dispose )
	{
		_disposers.Add( dispose );
		return dispose;
	}

	/// <summary>Listens to a change of a module ( or of the registry ) until Dispose.</summary>
	/// <returns>unsubscribe</returns>
	public Action Listen ( ModuleCore module, string change, Action<object> callback )
	{
		return Track( module.SetOnChange( change, callback ) );
	}
}

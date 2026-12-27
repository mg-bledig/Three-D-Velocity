/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.Collections.Generic;
using System.Threading;

namespace TDV
{
	public class Holder
	{
		// Membership and the right to run callbacks are protected by this guard.
		// Never call game code, dispose resources or wait for a worker under it.
		private readonly object guard = new object();
		private readonly List<object> projectors = new List<object>();
		private readonly Queue<object> retired = new Queue<object>();
		private int version;
		private bool added;
		private Thread thread;
		private Thread callbackOwner;
		private volatile bool running;
		private volatile bool stopRequested;
		private volatile bool requestedHault;
		private volatile bool m_haulted;

		public bool haulted
		{
			get { return m_haulted; }
			set { m_haulted = value; }
		}

		public virtual void add(object item)
		{
			lock (guard)
			{
				// Projector.Equals compares IDs. Membership belongs to the actual instance.
				foreach (object member in projectors)
					if (ReferenceEquals(member, item))
						return;
				foreach (object member in retired)
					if (ReferenceEquals(member, item))
						return;
				if (!stopRequested)
				{
					projectors.Add(item);
					added = true;
					version++;
					return;
				}
				// A creation already in progress when shutdown started still needs cleanup.
				retired.Enqueue(item);
			}
			drainIfIdle();
		}

		public void remove(object item)
		{
			lock (guard)
			{
				int i = projectors.FindIndex(member => ReferenceEquals(member, item));
				if (i < 0)
					return;
				retired.Enqueue(projectors[i]);
				projectors.RemoveAt(i);
				version++;
				if (projectors.Count == 0 && Options.mode == Options.Modes.freeForAll)
					added = false;
			}
			drainIfIdle();
		}

		public void startThread()
		{
			lock (guard)
			{
				if (running || stopRequested)
					return;
				thread = new Thread(activate);
				running = true;
				try { thread.Start(); }
				catch { running = false; throw; }
			}
		}

		private void activate()
		{
			try
			{
				while (!stopRequested)
				{
					int start = Environment.TickCount;
					hault();
					runPass();
					if (stopRequested || finishAfterPass())
						break;
					int remaining = Common.intervalMS - (Environment.TickCount - start);
					if (remaining > 0)
						Thread.Sleep(remaining);
					if (finishWhenEmpty())
						break;
				}
			}
			catch (Exception e)
			{
				Common.handleError(e);
			}
			finally
			{
				haulted = false;
				running = false;
			}
		}

		private void runPass()
		{
			object[] snapshot;
			int pass;
			lock (guard)
			{
				if (stopRequested || callbackOwner != null)
					return;
				snapshot = projectors.ToArray();
				pass = version;
			}
			foreach (object item in snapshot)
			{
				lock (guard)
				{
					if (pass != version || stopRequested || callbackOwner != null)
						break;
					callbackOwner = Thread.CurrentThread;
				}
				try { update(item); }
				finally { drainRetired(true); }
			}
		}

		protected virtual void update(object item)
		{
			Projector p = (Projector)item;
			if (p.isTerminated)
				remove(p);
			else
				p.move();
		}

		protected virtual bool finishAfterPass() { return false; }

		protected virtual bool finishWhenEmpty()
		{
			bool finished = Interaction.isFFAFinished() || Options.abortGame
				|| Options.serverEndedGame || Options.requestedShutdown;
			lock (guard)
			{
				// An empty FFA holder must remain available for new players.
				if (projectors.Count != 0 || !(added || finished))
					return false;
				stopRequested = true;
				return true;
			}
		}

		public bool stopped
		{
			get { lock (guard) return stopRequested && !running && callbackOwner == null && retired.Count == 0; }
		}

		public Thread getAssociatedThread()
		{
			lock (guard) return thread;
		}

		public bool isEmpty()
		{
			lock (guard) return projectors.Count == 0;
		}

		public bool changeHaultStatus()
		{
			lock (guard) return requestedHault = !requestedHault;
		}

		public bool changeHaultStatus(bool status)
		{
			lock (guard) return requestedHault = status;
		}

		internal bool waitForHalt()
		{
			// A cancelled pause must never be mistaken for permission to save or load.
			var wait = System.Diagnostics.Stopwatch.StartNew();
			while (!stopRequested && !Options.requestedShutdown && (requestedHault || Options.isPaused)) {
				if (haulted)
					return true;
				if (wait.ElapsedMilliseconds >= 5000) {
					System.Diagnostics.Trace.TraceWarning("Timed out waiting for the holder to pause.");
					return false;
				}
				Thread.Sleep(10);
			}
			return false;
		}

		private void hault()
		{
			while (!stopRequested && (requestedHault || Options.isPaused))
			{
				if (Interaction.isGameFinished() && !Options.isLoading)
				{
					requestedHault = false;
					break;
				}
				haulted = true;
				Thread.Sleep(200);
			}
			haulted = false;
		}

		public void clear()
		{
			detachAll(false, null);
		}

		// In-flight load runs inside the player's move. Keep that instance alive while
		// the old world is cleared, then let load() re-register it with the saved ID.
		internal bool clearForLoad(Projector player)
		{
			return detachAll(false, player);
		}

		public void stopNow()
		{
			detachAll(true, null);
		}

		private bool detachAll(bool stop, Projector retained)
		{
			bool loadingOnWorker;
			lock (guard)
			{
				// A concurrent remove or stop may already own the player's cleanup.
				if (retained != null && (stopRequested || !projectors.Exists(p => ReferenceEquals(p, retained))))
					return false;
				stopRequested |= stop;
				foreach (object item in projectors)
					if (!ReferenceEquals(item, retained))
						retired.Enqueue(item);
				projectors.Clear();
				version++;
				added = false;
				loadingOnWorker = retained != null && callbackOwner == Thread.CurrentThread;
			}
			if (retained != null)
				Interaction.removeFromObjectTable(retained.id, retained);
			if (loadingOnWorker)
				drainRetired(false);
			else
				drainIfIdle();
			return true;
		}

		private void drainIfIdle()
		{
			lock (guard)
			{
				if (callbackOwner != null || retired.Count == 0)
					return;
				callbackOwner = Thread.CurrentThread;
			}
			drainRetired(true);
		}

		// Only the callback owner drains. Keep the head visible until cleanup returns
		// so duplicate removes, clears and recursive callbacks cannot retire it twice.
		private void drainRetired(bool releaseOwner)
		{
			Exception failure = null;
			while (true)
			{
				object item;
				lock (guard)
				{
					if (retired.Count == 0)
					{
						if (releaseOwner)
							callbackOwner = null;
						break;
					}
					item = retired.Peek();
				}
				try { release(item); }
				catch (Exception e) { if (failure == null) failure = e; }
				finally { lock (guard) retired.Dequeue(); }
			}
			if (failure != null)
				throw failure;
		}

		protected virtual void release(object item)
		{
			Projector p = (Projector)item;
			try
			{
				if (!p.isTerminated)
					p.requestingTerminate();
				p.freeResources();
			}
			finally { Interaction.removeFromObjectTable(p.id, p); }
		}

		public bool isRunning() { return running; }
	}
}

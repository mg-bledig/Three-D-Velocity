/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.Speech.Synthesis;
using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Text;
using System.Diagnostics;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
using System.Threading;

namespace TDV
{
	/// <summary>
	/// Output speech using a common screen reader or SAPI. Both 32-bit and 64-bit environments are supported with respect to the NVDA screen-reader.
	/// </summary>
	public class SapiSpeech
	{
		// For the 32-bit versions, we'll keep the function names the same as in the headers.
		[DllImport("nvdaControllerClient32.dll", CharSet = CharSet.Unicode)]
		static extern int nvdaController_speakText(String text);
		[DllImport("nvdaControllerClient32.dll", CharSet = CharSet.Unicode)]
		static extern int nvdaController_cancelSpeech();
		[DllImport("nvdaControllerClient32.dll", CharSet = CharSet.Unicode)]
		static extern int nvdaController_testIfRunning();

		// For the 64-bit counterparts, we'll use the nvdaController64 prefix.
		[DllImport("nvdaControllerClient64.dll", EntryPoint = "nvdaController_speakText", CharSet = CharSet.Unicode)]
		static extern int nvdaController64_speakText(String text);
		[DllImport("nvdaControllerClient64.dll", EntryPoint = "nvdaController_cancelSpeech", CharSet = CharSet.Unicode)]
		static extern int nvdaController64_cancelSpeech();
		[DllImport("nvdaControllerClient64.dll", EntryPoint = "nvdaController_testIfRunning", CharSet = CharSet.Unicode)]
		static extern int nvdaController64_testIfRunning();


		/// <summary>
		/// Describes speaking methods.
		/// </summary>
		public enum SpeakFlag
		{
			/// <summary>
			/// Start the message and immediately return.
			/// </summary>
			none,
			/// <summary>
			/// The thread blocks until the message finishes speaking.
			/// </summary>
			noInterrupt,
			/// <summary>
			/// The thread blocks until the message finishes speaking, and the currently speaking message, if any, will be flushed.
			/// </summary>
			noInterruptButStop,
			/// <summary>
			/// The thread blocks until a key is pressed or the message finishes speaking.
			/// </summary>
			interruptable,
			/// <summary>
			/// The thread blocks until a key is pressed or the message finishes speaking, and the currently speaking message, if any, will be flushed.
			/// </summary>
			interruptableButStop
		}

		/// <summary>
		/// Defines what screen reader to use.
		/// </summary>
		public enum SpeechSource
		{
			notSet,
			SAPI,
			auto
		}
		private static SpeechSynthesizer voice = null;
		private static Stopwatch watch = new Stopwatch();
		public static float screenReaderRate = 0f; // How many ms to speak one word.
		private static long timeRequiredToSpeak = 0; // How many ms will be required to speak the current string of text?
		private static string lastSpokenString = "";
		private static Type JAWS, winEyes;
		private static Object oJAWS, oWinEyes;
		private static SpeechSource m_source;
		public static SpeechSource source
		{
			get { return m_source; }
		}

		private static bool sapiFailed;

		// Loading preferences must not require a working synthesizer. Recorded menus
		// may never need one, and a temporary fallback must not change the saved source.
		public static void setSource(SpeechSource source)
		{
			m_source = source;
		}

		private static void disableSapi(Exception error)
		{
			sapiFailed = true;
			Trace.WriteLine(error);
			SpeechSynthesizer failed = voice;
			voice = null;
			try { failed?.Dispose(); }
			catch (Exception e) { Trace.WriteLine(e); }
		}

		private static bool trySapi(string text)
		{
			if (sapiFailed)
				return false;
			try {
				if (voice == null)
					voice = new SpeechSynthesizer();
				watch.Reset();
				Prompt prompt = voice.SpeakAsync(text);
				// A short prompt can finish before the first state check.
				Stopwatch wait = Stopwatch.StartNew();
				while (!prompt.IsCompleted && voice.State != SynthesizerState.Speaking) {
					if (wait.ElapsedMilliseconds >= 1000)
						throw new TimeoutException("SAPI did not start speaking.");
					Thread.Sleep(1);
				}
				return true;
			}
			catch (Exception e) {
				disableSapi(e);
				return false;
			}
		}

		private static bool tryScreenReader(string text, bool interrupt)
		{
			bool jawsSpoke = initializeJAWS() && sayThroughJAWS(text, interrupt);
			if (!jawsSpoke && !callNvda(() => Environment.Is64BitProcess ? nvdaController64_speakText(text) : nvdaController_speakText(text)))
				return false;
			startSpeakTimerOn(text);
			return true;
		}

		private static bool callNvda(Func<int> call)
		{
			try { return call() == 0; }
			catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException || e is BadImageFormatException) {
				Trace.WriteLine(e);
				return false;
			}
		}

		public static void speak(String sayString)
		{
			speak(sayString, SpeakFlag.none);
		}

		/// <summary>
		/// Expands a string so that numbers are written out in their word equivalents. This function is used to give the API an idea of how many words are in a number in the given string so that speech delays can be properly assessed. This function does not insert hyphens between number words, since we use white space to count the number of words in a string. So fifty-five is returned as fifty five.
		/// </summary>
		/// <param name="text">The string to process.</param>
		/// <returns>The expanded string. For example, 'there are 55 lines to go' would be expanded to 'there are fifty five lines to go'</returns>
		private static String processText(String text)
		{
			String res = "";
			String[] splits = text.Split(' ');
			String s = "";
			float f = 0f;
			for (int i = 0, n = splits.Length; i < n; i++) {
				s = splits[i];
				if (float.TryParse(s, out f))
					s = SelfVoice.convertToWords(s);
				res += s + " ";
			}
			return res;
		}

		/// <summary>
		/// Says something through the speech source.
		/// </summary>
		/// <param name="sayString">The string to speak</param>
		/// <param name="flag">The way the string should be spoken. For example, if noInterrupt is passed, then the thread is halted until the message is finished speaking. See the flags enum for a description of each flag.</param>
		public static void speak(string sayString, SpeakFlag flag)
		{
			trySpeak(sayString, flag);
		}

		internal static bool trySpeak(string sayString, SpeakFlag flag)
		{
			bool interrupt = flag == SpeakFlag.interruptableButStop || flag == SpeakFlag.noInterruptButStop;
			if (interrupt)
				purge();
			sayString = processText(sayString);
			lastSpokenString = sayString;
			bool spoken = source == SpeechSource.auto
				? tryScreenReader(sayString, interrupt) || trySapi(sayString)
				: trySapi(sayString) || tryScreenReader(sayString, interrupt);
			if (!spoken) {
				Options.recordedFallback = true;
				return false;
			}
			if (flag == SpeakFlag.none)
				return true;
			if (flag == SpeakFlag.interruptable || flag == SpeakFlag.interruptableButStop) {
				while (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown()) { // So the loop doesn't break if we hold ENTER for too long.
					if (Options.requestedShutdown || !isSpeaking())
						break;
					Thread.Sleep(0);
				}
			}
			while (!Options.requestedShutdown && isSpeaking()) {
				if (flag == SpeakFlag.interruptable || flag == SpeakFlag.interruptableButStop) {
					if (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown())
						break;
				}
				Thread.Sleep(10);
			}
			return true;
		}

		/// <summary>
		/// Gets the last spoken string.
		/// </summary>
		/// <returns>The last string to be spoken by the speech source</returns>
		public static string getRepeat()
		{
			return lastSpokenString;
		}

		/// <summary>
		/// Applicable to SpeechSource.SAPI only.
		/// </summary>
		/// <returns>True if the TTS is speaking, false otherwise</returns>
		public static bool isSpeaking()
		{
			if (watch.IsRunning)
				return watch.ElapsedMilliseconds < timeRequiredToSpeak;
			try { return voice != null && voice.State == SynthesizerState.Speaking; }
			catch (Exception e) {
				disableSapi(e);
				return false;
			}
		}

		/// <summary>
		/// Stops speech. This method guarantees that when it returns, both SAPI and the screen reader will be stopped. We achieve this by blocking on the asyncCancel function for SAPI.
		/// </summary>
		public static void purge()
		{
			watch.Reset();
			timeRequiredToSpeak = 0;
			if (voice != null) {
				try {
					voice.SpeakAsyncCancelAll();
				} catch (OperationCanceledException) {
				} catch (Exception e) {
					disableSapi(e);
				}
				// Allow cancellation to finish without blocking a recorded menu indefinitely.
				Stopwatch wait = Stopwatch.StartNew();
				while (isSpeaking() && wait.ElapsedMilliseconds < 1000)
					Thread.Sleep(1);
			}
			if (JAWS != null) {
				stopJAWSSpeech();
			}
			callNvda(() => Environment.Is64BitProcess ? nvdaController64_cancelSpeech() : nvdaController_cancelSpeech());
		}

		/// <summary>
		/// This method should be run just before the program shuts down. It will reinstate the JAWS keyboard hook.
		/// </summary>
		public static void cleanUp()
		{
			enableJAWSHook();
		}

		/// <summary>
		/// Reinstates the JAWS keyboard hook.
		/// </summary>
		public static void enableJAWSHook()
		{
			if (JAWS == null)
				return;
			invokeJAWSMethod("Enable", new Object[] { true });
		}

		/// <summary>
		/// Disables the JAWS keyboard hook.
		/// </summary>
		public static void disableJAWSHook()
		{
			if (!initializeJAWS())
				return;
			invokeJAWSMethod("Disable");
		}

		private static bool initializeJAWS()
		{
			if (JAWS != null)
				return true;
			try {
				Type type = Type.GetTypeFromProgID("FreedomSci.JawsApi");
				if (type == null)
					return false;
				oJAWS = Activator.CreateInstance(type);
				JAWS = type;
				return true;
			}
			catch (Exception e) {
				Trace.WriteLine(e);
				return false;
			}
		}
		private static bool initializeWinEyes()
		{
			try {
				if (winEyes != null)
					return true;
				winEyes = Type.GetTypeFromProgID("GWSpeak.Speak");
				if (winEyes == null)
					return false;
				oWinEyes = Activator.CreateInstance(winEyes);
				return true;
			} catch {
				winEyes = null;
			}
			return false;
		}

		private static bool invokeJAWSMethod(String methodName, params Object[] args)
		{
			if (JAWS == null)
				return false;
			try {
				return true.Equals(JAWS.InvokeMember(methodName, System.Reflection.BindingFlags.InvokeMethod, null, oJAWS, args));
			}
			catch (Exception e) {
				Trace.WriteLine(e);
				return false;
			}
		}

		private static bool invokeWinEyesMethod(String methodName, params Object[] args)
		{
			if (winEyes == null)
				return false;
			Process[] names = Process.GetProcessesByName("wineyes");
			if (names.Length == 0)
				return false;
			winEyes.InvokeMember(methodName, System.Reflection.BindingFlags.InvokeMethod, null, oWinEyes, args);
			return true;
		}

		private static bool sayThroughJAWS(String text, bool stop)
		{
			return invokeJAWSMethod("SayString", new Object[] { text, stop });
		}
		private static void stopJAWSSpeech()
		{
			invokeJAWSMethod("StopSpeech");
		}
		private static bool sayThroughWinEyes(String text)
		{
			return invokeWinEyesMethod("SpeakString", new Object[] { text });
		}
		private static void stopWinEyesSpeech()
		{
			invokeWinEyesMethod("Silence");
		}

		public static void playOrSpeakMenu(String soundFile, String text)
		{
			Common.executeSvOrSr(() => DSound.playAndWait(soundFile), () => speak(text, SpeakFlag.noInterrupt), Options.menuVoiceMode);
		}

		public static void playOrSpeakStatus(String soundFile, String text)
		{
			Common.executeSvOrSr(() => DSound.playAndWait(soundFile), () => speak(text, SpeakFlag.noInterrupt), Options.statusVoiceMode);
		}

		private static void startSpeakTimerOn(String text)
		{
			timeRequiredToSpeak = (long)(text.Split(' ').Length * (screenReaderRate > 0 ? screenReaderRate : 350f));
			watch.Reset();
			watch.Start();
		}

	}
}

using System;

namespace AwacNative;

internal static class ModePresentation
{
	internal static bool IsModeAction(string action)
	{
		switch (action)
		{
		case "normal":
		case "maintenance":
		case "acquire":
		case "release":
			return true;
		default:
			return false;
		}
	}

	internal static bool IsTransition(string state)
	{
		switch (state)
		{
		case "Draining":
		case "Restoring":
		case "Preparing training":
		case "Releasing training":
			return true;
		default:
			return false;
		}
	}

	private static bool IsConnectionState(string state)
	{
		switch (state)
		{
		case "Fault":
		case "Disconnected":
		case "Reconnecting":
		case "Recovering":
		case "Starting":
			return true;
		default:
			return false;
		}
	}

	private static string Requested(string action)
	{
		return action switch
		{
			"normal" => "Restoring normal", 
			"maintenance" => "Draining for maintenance", 
			"acquire" => "Preparing training", 
			"release" => "Releasing training", 
			_ => "", 
		};
	}

	private static bool TargetObserved(string state, string action)
	{
		switch (state)
		{
		case "Maintenance":
			if (!(action == "maintenance") && !(action == "release"))
			{
				break;
			}
			return true;
		case "Normal":
			if (!(action == "normal"))
			{
				break;
			}
			return true;
		case "Training":
			if (!(action == "acquire"))
			{
				break;
			}
			return true;
		}
		return false;
	}

	internal static bool UseRequestIcon(string state, string action)
	{
		bool flag = IsModeAction(action) && !IsTransition(state);
		if (flag)
		{
			bool flag2;
			switch (state)
			{
			case "Fault":
			case "Recovering":
			case "Starting":
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = !flag2;
		}
		if (flag)
		{
			return !TargetObserved(state, action);
		}
		return false;
	}

	internal static bool IsBusy(string state, string action, bool verify)
	{
		bool flag = state != "Fault";
		if (flag)
		{
			bool flag2 = IsTransition(state);
			if (!flag2)
			{
				bool flag3;
				switch (state)
				{
				case "Recovering":
				case "Reconnecting":
				case "Starting":
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				flag2 = flag3;
			}
			flag = flag2 || IsModeAction(action) || verify;
		}
		return flag;
	}

	internal static string ModeLabel(string state, string action, bool verify)
	{
		bool flag = IsTransition(state);
		if (!flag)
		{
			bool flag2;
			switch (state)
			{
			case "Fault":
			case "Recovering":
			case "Starting":
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2;
		}
		if (flag)
		{
			return state;
		}
		if (TargetObserved(state, action))
		{
			return state + " · confirming request";
		}
		if (IsModeAction(action))
		{
			string text = Requested(action);
			flag = ((state == "Disconnected" || state == "Reconnecting") ? true : false);
			return text + (flag ? " · awaiting telemetry" : "");
		}
		if (IsConnectionState(state))
		{
			return state;
		}
		if (!verify)
		{
			return state;
		}
		return "Verifying state";
	}

	internal static string ProgressLabel(string state, string action, bool verify)
	{
		if (IsTransition(state))
		{
			return "Waiting for controller to commit the operating mode…";
		}
		bool flag;
		switch (state)
		{
		case "Recovering":
		case "Reconnecting":
		case "Starting":
		case "Disconnected":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return "Waiting for verified controller telemetry…";
		}
		if (TargetObserved(state, action))
		{
			return "Controller reports target mode · awaiting request acknowledgement…";
		}
		if (IsModeAction(action))
		{
			return "Request submitted · waiting for controller progress…";
		}
		if (!verify)
		{
			return "";
		}
		return "Checking the committed state after the request…";
	}

	internal static string AiLabel(string mode, string state, string preference, bool ready, string action, bool verify)
	{
		switch (state)
		{
		case "Fault":
			return "Fault";
		case "Recovering":
			return "Recovering";
		case "Starting":
			return "Unavailable";
		default:
		{
			if (IsTransition(state))
			{
				return state;
			}
			if (TargetObserved(state, action))
			{
				if (!(mode == "maintenance"))
				{
					if (!(mode == "training"))
					{
						return "Verifying state";
					}
					return "Training";
				}
				return "Maintenance";
			}
			if (IsModeAction(action))
			{
				if (!(action == "maintenance"))
				{
					if (!(action == "normal"))
					{
						return Requested(action);
					}
					return "Restoring";
				}
				return "Draining";
			}
			if ((state == "Disconnected" || state == "Reconnecting") ? true : false)
			{
				return "Unavailable";
			}
			if (verify)
			{
				return "Verifying state";
			}
			if (mode == "maintenance")
			{
				return "Maintenance";
			}
			if (mode == "training")
			{
				return "Training";
			}
			if (mode != "normal")
			{
				return "Unavailable";
			}
			if (action == "ai-disable")
			{
				return "Disabling";
			}
			if (action == "ai-enable")
			{
				return "Enabling";
			}
			bool flag = !ready;
			if (flag)
			{
				bool flag2 = ((preference == "Disabling" || preference == "Enabling") ? true : false);
				flag = !flag2;
			}
			if (flag)
			{
				return "Unavailable";
			}
			return preference;
		}
		}
	}

	internal static bool ModeActionAllowed(string action, string mode, bool gate, string localLease, string controllerLease)
	{
		if (!gate)
		{
			return false;
		}
		bool flag = localLease == "None" && controllerLease == "None recorded";
		switch (action)
		{
		case "normal":
		case "acquire":
			return mode == "maintenance" && flag;
		case "maintenance":
			return mode == "normal" && flag;
		case "release":
			return mode == "training" && localLease == "Local token" && controllerLease == "Held";
		default:
			return false;
		}
	}

	internal static bool NormalReady(string mode, string state, bool ready, bool fresh)
	{
		return fresh && mode == "normal" && state == "Normal" && ready;
	}

	internal static bool AiRetry(string mode, string state, string phase, bool fresh)
	{
		bool flag = fresh && mode == "normal" && state == "Not ready";
		if (flag)
		{
			bool flag2 = ((phase == "Disabling" || phase == "Enabling") ? true : false);
			flag = flag2;
		}
		return flag;
	}

	internal static void Verify()
	{
		Check(AiLabel("maintenance", "Maintenance", "Enabled", ready: true, "", verify: false) == "Maintenance", "maintenance overrides enable preference");
		Check(AiLabel("maintenance", "Restoring", "Enabled", ready: false, "normal", verify: false) == "Restoring", "restoration remains transitional");
		Check(AiLabel("normal", "Normal", "Enabled", ready: true, "maintenance", verify: false) == "Draining", "pending drain presentation");
		Check(AiLabel("normal", "Normal", "Enabled", ready: false, "", verify: true) == "Verifying state", "fresh observation gate");
		Check(AiLabel("normal", "Normal", "Enabled", ready: true, "", verify: false) == "Enabled", "normal preference");
		Check(AiLabel("normal", "Normal", "Disabled", ready: true, "", verify: false) == "Disabled", "normal disabled preference");
		Check(AiLabel("training", "Training", "Enabled", ready: true, "", verify: false) == "Training", "training locked");
		Check(AiLabel("normal", "Fault", "Enabled", ready: false, "maintenance", verify: false) == "Fault", "fault not masked");
		Check(AiLabel("normal", "Disconnected", "Enabled", ready: false, "", verify: false) == "Unavailable", "no fabricated availability");
		Check(IsBusy("Draining", "", verify: false) && IsBusy("Restoring", "", verify: false) && IsBusy("Preparing training", "", verify: false) && IsBusy("Releasing training", "", verify: false), "observed progress");
		Check(IsBusy("Normal", "maintenance", verify: false) && IsBusy("Maintenance", "normal", verify: false) && IsBusy("Normal", "", verify: true), "pending progress");
		Check(!IsBusy("Maintenance", "", verify: false) && !IsBusy("Normal", "", verify: false) && !IsBusy("Training", "", verify: false) && !IsBusy("Fault", "maintenance", verify: true), "settled progress stops");
		Check(ModeLabel("Fault", "normal", verify: true) == "Fault" && !UseRequestIcon("Fault", "normal"), "fault priority");
		Check(ModeLabel("Restoring", "normal", verify: true) == "Restoring" && !UseRequestIcon("Restoring", "normal"), "observed transition priority");
		Check(ModeLabel("Normal", "", verify: true) == "Verifying state", "no stale committed display after receipt");
		Check(ModeLabel("Maintenance", "maintenance", verify: false) == "Maintenance · confirming request", "committed target not mislabeled as draining");
		Check(AiLabel("maintenance", "Maintenance", "Enabled", ready: true, "maintenance", verify: false) == "Maintenance", "target mode overrides pending drain");
		Check(ModeLabel("Reconnecting", "maintenance", verify: false) == "Draining for maintenance · awaiting telemetry", "pending communication loss remains visibly pending");
		Check(!ModeActionAllowed("maintenance", "maintenance", gate: true, "None", "None recorded"), "repeated drain blocked");
		Check(ModeActionAllowed("normal", "maintenance", gate: true, "None", "None recorded"), "normal restoration allowed");
		Check(!ModeActionAllowed("normal", "maintenance", gate: false, "None", "None recorded"), "freshness lock");
		Check(!ModeActionAllowed("release", "training", gate: true, "None", "Held"), "lease ownership retained");
		Check(!NormalReady("maintenance", "Maintenance", ready: true, fresh: true) && !AiRetry("maintenance", "Not ready", "Disabling", fresh: true), "maintenance AI and model controls disabled");
		Check(!NormalReady("normal", "Normal", ready: true, fresh: false), "no model load before fresh observation");
		Check(NormalReady("normal", "Normal", ready: true, fresh: true), "normal AI and model controls restored");
		static void Check(bool ok, string name)
		{
			if (!ok)
			{
				throw new InvalidOperationException("Operating-mode self-check: " + name);
			}
		}
	}
}

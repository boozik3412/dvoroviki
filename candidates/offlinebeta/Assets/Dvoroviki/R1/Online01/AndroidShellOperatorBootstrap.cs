#nullable enable
using System;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.InternalChannel01;
using Dvoroviki.R1.InternalChannel02;
using Dvoroviki.R1.Presentation;
using UnityEngine;

namespace Dvoroviki.R1.Online01
{
    // No network, local profile access or native capability activation. Only observes current
    // OS-authenticated provider state and wires the already existing UI/lease composition.
    public sealed class AndroidShellOperatorBootstrap : MonoBehaviour
    {
        private PinnedBindingOperatorAdapter? installed;
        private string generation="";
        private float nextPoll;
        private bool paused;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            if(!AndroidShellOperatorAuthority.CompiledForDedicatedAndroid)return;
            var root=new GameObject("Online01OperatorBootstrap");
            DontDestroyOnLoad(root);root.AddComponent<AndroidShellOperatorBootstrap>();
        }
        private void Update()
        {
            if(paused || Time.unscaledTime<nextPoll)return;
            nextPoll=Time.unscaledTime+0.25f;
            try
            {
                string current=AndroidShellOperatorAuthority.ReadCurrentGeneration();
                if(installed!=null && generation==current)
                { installed.VerifyCurrent(InternalChannelLease.DescriptorSha256,InternalChannelContractV1.Manifest);return; }
                Clear();
                var candidate=AndroidShellOperatorAuthority.PrepareCurrent(out string actualGeneration);
                if(actualGeneration!=current){candidate.Dispose();throw new ChannelFault("operator_generation_changed");}
                installed=candidate;generation=actualGeneration;
                InternalChannelBootstrap.InstallTrustedOperatorAuthority(candidate);
            }
            catch(Exception) { Clear(); } // No payload/error-text logging or fallback authority.
        }
        private void OnApplicationPause(bool value)
        { paused=value;if(value)Clear();else nextPoll=0; }
        private void OnDestroy() => Clear();
        private void Clear()
        {
            var prior=installed;installed=null;generation="";
            if(prior==null)return;
            prior.Dispose(); // Existing leases become sticky-refused; old async writes cannot revive.
            InternalChannelBootstrap.RemoveTrustedOperatorAuthority(prior);
        }
    }
}

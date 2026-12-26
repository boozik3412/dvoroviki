#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.InternalChannel01;
using Dvoroviki.R1.Online01;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.UI;
using System.Threading;

namespace Dvoroviki.R1.Presentation
{
    public static class InternalChannelBootstrap
    {
        private static IInternalChannelOperatorAuthority? authority;
        // Only trusted candidate/operator integration may call this. No UI or JSON flag installs a verifier.
        public static int Revision { get; private set; }
        public static void InstallTrustedOperatorAuthority(IInternalChannelOperatorAuthority verifiedSource)
        { authority=verifiedSource ?? throw new ArgumentNullException(nameof(verifiedSource));Revision++; }
        public static void RemoveTrustedOperatorAuthority(IInternalChannelOperatorAuthority expected)
        { if(ReferenceEquals(authority,expected)){authority=null;Revision++;} }
        public static bool DedicatedBuild
        {
            get
            {
#if UNITY_ANDROID && DV_ANDROID_INTERNAL_TEST_CHANNEL && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }
        public static bool CanOffer => UnavailableCode == string.Empty;
        public static string UnavailableCode
        {
            get
            {
                if(!DedicatedBuild)return "channel_inactive";
                // The package deadline is fixed even before an operator authority has been installed.
                if(DateTimeOffset.UtcNow >= InternalChannelContractV1.NotAfter)return "channel_expired";
                if(authority==null)return "channel_inactive";
                try { authority.VerifyCurrent(InternalChannelLease.DescriptorSha256,InternalChannelContractV1.Manifest);return string.Empty; }
                catch(ChannelFault error) { return error.Code switch
                {
                    "channel_expired" or "operator_expired" or "operator_generation_changed" or "operator_bootstrap_disabled" => error.Code,
                    _ => "channel_inactive"
                }; }
                catch(Exception) { return "channel_inactive"; }
            }
        }
        public static InternalChannelLease ChooseInternal()
        {
            string unavailable=UnavailableCode;
            if(unavailable.Length!=0)throw new ChannelFault(unavailable);
            byte[] descriptor=(Resources.Load<TextAsset>("InternalChannel01/channel-v1") ?? throw new ChannelFault("descriptor_missing")).bytes;
            // Application's own installed APK, never an arbitrary path/URL supplied by the UI.
            string path=Application.dataPath;
            if(!Path.IsPathFullyQualified(path)||!path.EndsWith(".apk",StringComparison.OrdinalIgnoreCase))throw new ChannelFault("candidate_identity_missing");
            string hash;using(var stream=File.OpenRead(path))using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
            return new InternalChannelLease(descriptor,hash,authority!,DedicatedBuild,true);
        }
    }
    public sealed partial class R1Panel
    {
        private InternalChannelLease? internalChannel;
        private readonly InternalChannelFlow channelFlow = new InternalChannelFlow();
        private Button? internalCancel;
        private int operatorOfferRevision;
        private bool? operatorEntryObserved;
        private float operatorEntryPollAt;
        private string channelUnavailableCode37=string.Empty;
        private bool InternalChannelAvailable
        {
            get
            {
                if(internalChannel==null)return false;
                // Preserve the first typed failure: CheckOperator cancels the lease and later probes
                // can only report channel_expired, even when the original cause was revocation.
                if(channelUnavailableCode37.Length!=0)return false;
                try
                {
                    internalChannel.CheckOperator();
                    if(!internalChannel.Expired)return true;
                    channelUnavailableCode37="session_expired";
                }
                catch(Exception error){channelUnavailableCode37=ConnectionFailure(error).Code;}
                return false;
            }
        }
        private R1HttpApi CreateCurrentApi() => new R1HttpApi(internalChannel==null?R1FixtureEndpoint.Current:new Uri(InternalChannelContractV1.Origin),true,codec!,channel:internalChannel);
        private void OfferInternalChannel()
        {
            internalCancel=null;
            if(!InternalChannelBootstrap.DedicatedBuild)return;
            Paragraph("Внутренний тест по USB · только синтетический профиль. Это не внешний beta-канал и не подтверждение возраста.",14);
            OfferOperatorEntryControl();
            if(internalChannel!=null)
            {
                bool connecting=channelFlow.Phase==InternalChannelPhase.Connecting;
                Paragraph(connecting ? "Подключаем текущий профиль. Можно отменить и продолжить без сети." : "Внутренний сеанс подключён. Результаты подтверждает сервер.");
                internalCancel=ActionButton("InternalChannelOff",connecting?"Отменить подключение":"Продолжить без сети",()=>
                {
                    StopInternalChannel();
                    ShowAccount();
                    feedback="Подключение закрыто. Истории, задачи и тренировка доступны без сети. Сохранения и результаты, ожидающие проверки, не удалены.";
                    PublishFeedback();
                },true);
                return;
            }
            if(channelFlow.Phase==InternalChannelPhase.Expired)
                Paragraph("Сетевой доступ закончился. Для нового подключения нужно снова подготовить тестовый доступ. Пока можно продолжить без сети.");
            else if(channelFlow.Phase==InternalChannelPhase.Refused)
                Paragraph("Не удалось подключить этот профиль к сетевой игре. Сохранения и результаты, ожидающие проверки, не удалены.");
            if(!InternalChannelBootstrap.CanOffer)
            {
                Paragraph(OfflineChannelMessage37(InternalChannelBootstrap.UnavailableCode));
                return;
            }
            ActionButton("InternalChannelChoose","Явно подключить текущий профиль",ChooseAndConnectInternal);
        }
        private void OfferOperatorEntryControl()
        {
            if(!AndroidShellOperatorAuthority.CompiledForDedicatedAndroid)return;
            bool? open=null;
            try { open=AndroidShellOperatorAuthority.ReadLocalEntryEnabled(); }
            catch(Exception) { Paragraph("Состояние операторского входа не подтверждено. Можно попытаться безопасно закрыть его."); }
            operatorEntryObserved=open;
            if(open==false)
            {
                Paragraph("Операторский вход закрыт. После открытия оператор сможет подготовить тестовый доступ. Подключение к сети выполняется отдельно.");
                ActionButton("OnlineOperatorEntryOpen","Открыть операторский вход",()=>ChangeOperatorEntry(true));
            }
            else
            {
                if(open==true)Paragraph("Операторский вход открыт. Для сети отдельно нужны текущие допуски оператора и явное подключение профиля.");
                ActionButton("OnlineOperatorEntryClose","Закрыть операторский вход",()=>ChangeOperatorEntry(false),true);
            }
        }
        private void ChangeOperatorEntry(bool open)
        {
            // Cancel existing network work first, keeping local data/outbox intact.
            StopInternalChannel();
            try
            {
                AndroidShellOperatorAuthority.SetLocalEntryEnabled(open);
                ShowAccount();
                feedback=open
                    ? "Операторский вход открыт приложением. Сеть не подключена; ожидается текущий допуск оператора."
                    : "Операторский вход закрыт приложением, состояние проверено. Локальные сохранения и очередь сохранены.";
                PublishFeedback();
            }
            catch(Exception)
            {
                ShowAccount();
                feedbackState.Error(page,"Не удалось подтвердить изменение входа. Сетевой сеанс остановлен. Проверьте состояние входа и при необходимости повторите закрытие.");
                PublishFeedback();
            }
        }
        private void ChooseAndConnectInternal()
        {
            if(busy || channelFlow.Phase==InternalChannelPhase.Connecting)return;
            // Reopen the same protected store, never detach a cancelled guard from an old async writer.
            StopInternalChannel();
            ConnectionStage stage=ConnectionStage.LocalStore;
            try
            {
                var nextLocal=new R1LocalProfile(storageRoot,slot);
                stage=ConnectionStage.OperatorLease;
                InternalChannelLease lease=InternalChannelBootstrap.ChooseInternal();
                local=nextLocal;internalChannel=lease;channelUnavailableCode37=string.Empty;channelFlow.BeginConnection(slot);
                ShowAccount();
                Run(async()=>{await ConnectProfile();ShowAccount();});
            }
            catch(Exception error)
            {
                var failure=ConnectionFailure(error); // Capture bounded public fields before resetting context.
                StopInternalChannel(InternalChannelPhase.Refused);
                if(IsOpen)ShowAccount();
                PublishConnectionFailure(stage,failure);
                feedbackState.Error(page,"Не удалось подключиться к сетевой игре. Сохранения не изменены. Нажми «В штаб», чтобы читать истории, решать задачи и тренироваться без сети.");
                PublishFeedback();
            }
        }
        private void TickInternalChannel()
        {
            if(AndroidShellOperatorAuthority.CompiledForDedicatedAndroid && IsOpen && page=="account" && !busy &&
                Time.unscaledTime>=operatorEntryPollAt)
            {
                operatorEntryPollAt=Time.unscaledTime+0.5f;
                bool? actual=null;
                try { actual=AndroidShellOperatorAuthority.ReadLocalEntryEnabled(); } catch(Exception) { }
                if(actual!=operatorEntryObserved){operatorEntryObserved=actual;ShowAccount();}
            }
            if(operatorOfferRevision!=InternalChannelBootstrap.Revision && !busy)
            {
                operatorOfferRevision=InternalChannelBootstrap.Revision;
                if(IsOpen && page=="account")ShowAccount();
            }
            if(internalChannel==null||InternalChannelAvailable)return;
            ContinueLocalAfterChannelLoss37(channelUnavailableCode37);
        }
        private static bool IsOfflineChannelFailure37(string code) =>
            code=="channel_expired" || code=="channel_revoked" || code=="channel_disabled" || code=="channel_unavailable";
        private static string OfflineChannelMessage37(string code)
        {
            string reason=code switch
            {
                "channel_expired" or "operator_expired" => "Срок тестового сетевого доступа закончился. Для подключения нужен новый тестовый доступ.",
                "session_expired" or "session_revoked" or "reauthentication_required" => "Сетевой вход закончился. Повторный вход доступен через «Профиль и сохранения», пока действует тестовый доступ.",
                "network_timeout" or "network_unavailable" or "channel_unavailable" => "Сервер сейчас не отвечает. Можно повторить подключение позже через «Профиль и сохранения».",
                "channel_revoked" or "channel_disabled" or "operator_generation_changed" or "operator_bootstrap_disabled" => "Тестовый сетевой доступ закрыт или изменён. Для подключения нужен действующий допуск.",
                _ => "Тестовый сетевой доступ недоступен. Его состояние можно проверить в «Профиль и сохранения»."
            };
            return reason+" Локальные сохранения и очередь результатов не удалены. Истории и задачи доступны без сети; «В штаб» возвращает к заботе о герое.";
        }
        private void ContinueLocalAfterChannelLoss37(string code)
        {
            string currentPage=page;
            float position=scroll?.verticalNormalizedPosition ?? 1;
            bool puzzleResult=currentPage=="puzzle" && visibleButtons.Exists(x=>x!=null && x.name=="PuzzleReview");
            StopInternalChannel(code=="channel_expired" || code=="operator_expired" || code=="session_expired"
                ? InternalChannelPhase.Expired : InternalChannelPhase.Refused);
            channelUnavailableCode37=code;LastErrorCode=code;
            if(!IsOpen)return;
            // Rebuild callbacks against the new local lifetime without restoring over an unsaved draft.
            // StopInternalChannel retains local, story position, answer lists and puzzle save-failure state.
            switch(currentPage)
            {
                case "story-page" when story!=null && presentation!=null: RenderStoryPage37(false); break;
                case "story-question" when presentation!=null: ShowStoryQuestion(); break;
                case "reflection" when presentation!=null: ShowReflection(); break;
                case "story-result" when story!=null && presentation!=null: ShowStoryResult(); break;
                case "puzzle" when puzzle!=null:
                    if(puzzleResult)ShowPuzzleResult();else ShowPuzzle();break;
                case "stories": ShowStories();break;
                case "puzzles": ShowPuzzles();break;
                case "network": ShowNetwork();break;
                case "account": ShowAccount();break;
                default: ShowMenu();break;
            }
            feedbackState.Error(page,OfflineChannelMessage37(code));PublishFeedback();
            if(page==currentPage && scroll!=null)scroll.verticalNormalizedPosition=position;
        }
        // Fixed diagnostic stages; Authentication covers the existing challenge/session API call.
        private enum ConnectionStage { LocalStore, OperatorLease, Health, Capabilities, DeviceProof, Authentication, Profile, Binding, SessionPersistence, Confirmation }
        private (string Code,int HttpStatus) ConnectionFailure(Exception error)
        {
            if(error is R1ApiException apiError)
            {
                string code=apiError.Code switch
                {
                    "network_unavailable" or "network_timeout" or "protocol_error" or "upgrade_required" or "channel_inactive" => apiError.Code,
                    _ => codec?.KnownErrorCode(apiError.Code) ?? "server_error"
                };
                return (code,apiError.HttpStatus>=100 && apiError.HttpStatus<=599 ? apiError.HttpStatus : 0);
            }
            if(error is ChannelFault fault)
            {
                string code=fault.Code switch
                {
                    "channel_inactive" or "channel_expired" or "channel_binding_mismatch" or "channel_binding_missing" or
                    "operator_binding_mismatch" or "operator_generation_changed" or "operator_native_shape" or "operator_native_binding" or
                    "operator_native_context_missing" or "operator_native_snapshot_missing" or "operator_bootstrap_disabled" or
                    "operator_component_readback_mismatch" or "operator_context_mismatch" or "operator_expired" or
                    "descriptor_shape" or "descriptor_mismatch" or "descriptor_pin_mismatch" or "descriptor_missing" or
                    "candidate_identity_missing" or "contract_mismatch" or "endpoint_denied" or "capabilities_missing" or
                    "capabilities_mismatch" or "session_denied" or "profile_mismatch" => fault.Code,
                    _ => "channel_inactive"
                };
                return (code,0);
            }
            return (error switch
            {
                PlatformNotSupportedException => "platform_not_supported",
                CryptographicException => "protected_state_unavailable",
                InvalidDataException => "protocol_error",
                OperationCanceledException => "operation_cancelled",
                IOException => "storage_unavailable",
                _ => "connection_failed"
            },0);
        }
        private void PublishConnectionFailure(ConnectionStage stage,(string Code,int HttpStatus) failure)
        {
            LastErrorCode=failure.Code;
            // Only enum/allowlisted code/bounded integer. Never Message, response, identity, signature or token.
            Debug.LogWarning("R1_ACTION_REFUSED stage="+stage+" code="+failure.Code+" http_status="+failure.HttpStatus);
        }
        private void RefuseCurrentConnection(Exception error,ConnectionStage stage,long generation,
            R1LocalProfile selectedLocal,R1HttpApi selectedApi,InternalChannelLease? lease)
        {
            if(lease==null || !channelFlow.IsCurrent(generation) || !ReferenceEquals(local,selectedLocal) ||
                !ReferenceEquals(api,selectedApi) || !ReferenceEquals(internalChannel,lease))return;
            var failure=ConnectionFailure(error);
            StopInternalChannel(InternalChannelPhase.Refused);
            if(IsOpen)ShowAccount();
            PublishConnectionFailure(stage,failure);
            feedbackState.Error(page,"Не удалось подключить этот профиль к сетевой игре. Сохранения и результаты, ожидающие проверки, не удалены. Нажми «В штаб»: истории, задачи и тренировка доступны без сети.");
            if(IsOpen)PublishFeedback();
        }
        private void StopInternalChannel(InternalChannelPhase reason=InternalChannelPhase.Local)
        {
            channelFlow.Leave(reason); // Invalidate old UI/connection completions before cancelling their requests.
            internalChannel?.Dispose();internalChannel=null;
            lifetime.Cancel();lifetime=new CancellationTokenSource();
            match?.Dispose();match=null;join=null;e02=null;
            // The old local object retains its cancelled lease. Never call SetInternalChannel(null).
            // Local reading/puzzles use their independent path; pending network records stay on disk.
            credentials?.Dispose();credentials=null;profile=null;capabilities=null;
            signer?.Dispose();signer=null;api?.Dispose();api=null;
            PreferLocalContent=true;ticket=null;personalAnswer=string.Empty;
            busy=false;activeUiOperation=0;activeRunMatchScope=null;internalCancel=null;
            feedbackState.ResetContext();LastErrorCode=string.Empty;
            // This synchronous owner transition restores only persistent navigation.
            // Old async finally blocks keep their generation/operation checks; old body controls stay disabled until rebuilt.
            if(back!=null)back.interactable=true;
        }
    }
}

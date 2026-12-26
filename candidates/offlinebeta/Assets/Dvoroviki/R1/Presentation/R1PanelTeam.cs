#nullable enable
using System;
using System.IO;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        // Shared view/session guards remain unchanged. Only a fresh new-codec GET supplies equipment.
        private async Task<ProfileState?> ReadTeamProfile(SocialRequest request, long intentRevision = 0)
        {
            request.Require(); long minimumRevision = Math.Max(intentRevision, profile!.revision);
            ProfileState fresh;
            try
            {
                fresh = await request.Api.GetProfileAsync(request.Credentials, request.Token);
                request.Require(); minimumRevision = Math.Max(minimumRevision, profile!.revision);
                TeamProfileReadback.Require(fresh, request.Credentials.ProfileKey, minimumRevision, WireContractPin.Sha256);
            }
            catch (Exception error) when (error is InvalidDataException || error is JsonException)
            { request.Require(); ShowTeam(); feedback = TeamProfileReadback.UnavailableMessage; PublishFeedback(); return null; }
            catch { request.Require(); throw; }
            request.Require(); request.Local.SaveSnapshot(fresh); profile = fresh;
            return fresh;
        }
        private async Task RefreshServerTeam()
        {
            SocialRequest request = CaptureSocialRequest();
            if (await ReadTeamProfile(request) == null) return;
            request.Require(); ShowTeam(); feedback = "Команда и экипировка обновлены по данным сервера."; PublishFeedback();
        }
        private async Task CheckTeamSelection(TeamHeroIntent intent)
        {
            SocialRequest request = CaptureSocialRequest();
            ProfileState? fresh = await ReadTeamProfile(request, intent.MinimumRevision);
            if (fresh == null) return;
            request.Require(); TeamSelectionState state = intent.Inspect(fresh);
            if (state != TeamSelectionState.Ready)
            {
                ShowTeam(); feedback = state == TeamSelectionState.AlreadyActive ? "Этот герой уже активен. Команда обновлена." :
                    state == TeamSelectionState.HeroUnavailable ? "Выбранный герой больше не входит в этот состав. Выбор не отправлен." : TeamProfileReadback.UnavailableMessage;
                PublishFeedback(); return;
            }
            Loadout command = intent.PrepareLoadout(fresh, WireContractPin.Sha256, Guid.NewGuid().ToString("D"));
            ProfileState actual;
            try { actual = await request.Api.PostAsync<Loadout, ProfileState>("/v1/profile/loadout", command, request.Credentials, request.Token); }
            catch (R1ApiException error) when (error.Code == "stale_revision")
            {
                request.Require();
                if (await ReadTeamProfile(request, fresh.revision) == null) return;
                request.Require(); ShowTeam();
                feedback = "Состав изменился на сервере и обновлён. Выбор не повторялся автоматически; выбери героя заново."; PublishFeedback(); return;
            }
            catch (Exception error) when (error is InvalidDataException || error is JsonException)
            {
                request.Require(); ShowTeam();
                feedback = "Ответ на выбор героя не подтверждён. Автоматического повтора нет; обнови команду. Сохранения и ожидающие результаты не удалены."; PublishFeedback(); return;
            }
            catch { request.Require(); throw; }
            request.Require();
            if (!intent.MatchesSelectionResult(actual, command)) throw new R1ApiException("protocol_error", 0);
            request.Local.SaveSnapshot(actual); profile = actual;
            ShowTeam(); feedback = "Активный герой подтверждён сервером. Текущая экипировка сохранена."; PublishFeedback();
        }
        private async Task RecruitServerHero(TeamRecruitIntent intent)
        {
            SocialRequest request = CaptureSocialRequest();
            ProfileState? fresh = await ReadTeamProfile(request);
            if (fresh == null) return;
            request.Require();
            if (!intent.Eligible(fresh)) { ShowTeam(); feedback = intent.Explanation(fresh); PublishFeedback(); return; }
            var command = new HeroChoice { command_id = Guid.NewGuid().ToString("D"), expected_revision = fresh.revision, archetype = intent.Archetype };
            ProfileState actual;
            try { actual = await request.Api.PostAsync<HeroChoice, ProfileState>("/v1/profile/recruit", command, request.Credentials, request.Token); }
            catch { request.Require(); throw; }
            request.Require();
            if (!intent.MatchesResult(actual)) throw new R1ApiException("protocol_error", 0);
            request.Local.SaveSnapshot(actual); profile = actual;
            ShowTeam(); feedback = HeroName(intent.Archetype) + " теперь в команде. Состав подтверждён сервером."; PublishFeedback();
        }
    }
}

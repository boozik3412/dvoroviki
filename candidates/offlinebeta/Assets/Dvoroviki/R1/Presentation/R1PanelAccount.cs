#nullable enable
using System;
using System.IO;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private R1LocalProfile? accountQaLocal;
        private IDeviceProof? accountQaProof;
        private R1Credentials? accountQaLogin;
        private R1Credentials? accountQaRevokedLogin;
        private string? accountQaRecovery;
        private string accountQaKey = string.Empty;
        private bool accountQaCreatedHere, accountQaDeleted;
        private async Task BeginAccountQa()
        {
            if (!FixtureEnabled || api == null || codec == null) throw new R1ApiException("policy_required", 0);
            if (accountQaLocal != null) { ShowAccountQa(); return; }
            // A wholly new namespace and signing key: never owner A/B server IDs.
            string qaRoot = MvpMigration.Contained(storageRoot, "qa-account-" + Guid.NewGuid().ToString("N"));
            accountQaLocal = new R1LocalProfile(qaRoot, "A");
            accountQaProof = R1PlatformSecurity.DeviceProof(accountQaLocal.DeviceRoot, true);
            accountQaLogin = await api.AuthenticateAsync(accountQaProof, null, "profile_login", lifetime.Token);
            ProfileState qa = await api.GetProfileAsync(accountQaLogin, lifetime.Token);
            if (qa.profile_key == local?.ProfileKey) throw new InvalidDataException("QA identity must be disjoint from the selected owner profile.");
            accountQaLocal.Bind(qa, api.Endpoint); accountQaLocal.SaveSession(accountQaLogin, api.Endpoint);
            accountQaKey = qa.profile_key; accountQaCreatedHere = true; ShowAccountQa();
        }
        private void RequireAccountQa()
        {
            if (!accountQaCreatedHere || accountQaDeleted || accountQaLocal == null || accountQaProof == null ||
                accountQaKey != accountQaLocal.ProfileKey || accountQaKey == local?.ProfileKey)
                throw new InvalidOperationException("Only this newly-created isolated QA profile may be changed.");
        }
        private void ShowAccountQa()
        {
            page = "account-qa"; Begin("Восстановление · тестовый профиль");
            Paragraph("Создан отдельный тестовый профиль. Восстановление, отзыв и удаление здесь никогда не обращаются к сохранениям А/Б владельца.", 16);
            if (accountQaDeleted)
            {
                Paragraph("Тестовый профиль удалён сервером. Исходные А/Б и их локальный прогресс сохранены.");
                ActionButton("AccountQaDone", "К своему профилю", ShowAccount); return;
            }
            RequireAccountQa();
            ActionButton("AccountQaIssueRecovery", "Получить одноразовый код восстановления", () => Run(async () =>
            {
                RequireAccountQa(); RecoveryKit kit = await new R1AccountFlow(api!).CreateRecoveryKit(accountQaProof!, accountQaKey, lifetime.Token);
                accountQaRecovery = kit.recovery_code; feedback = "Одноразовый код получен. Он не попадёт в журнал или снимок открытым текстом."; ShowAccountQa();
            }));
            if (accountQaRecovery != null)
            {
                InputField recovery = Input("AccountQaRecoveryCode", "Одноразовый код", accountQaRecovery);
                recovery.contentType = InputField.ContentType.Password; recovery.characterLimit = 256; recovery.ForceLabelUpdate();
                ActionButton("AccountQaRecover", "Восстановить этот профиль новым ключом", () => Run(async () =>
                {
                    RequireAccountQa(); string root = accountQaLocal!.NewRecoveryDeviceRoot();
                    IDeviceProof replacement = R1PlatformSecurity.DeviceProof(root, true);
                    try
                    {
                        R1Credentials next = await new R1AccountFlow(api!).Recover(replacement, accountQaKey, recovery.text, lifetime.Token);
                        accountQaLocal.ActivateRecoveredDeviceRoot(root, next.ProfileKey); accountQaLocal.SaveSession(next, api!.Endpoint);
                        accountQaRevokedLogin?.Dispose(); accountQaRevokedLogin = accountQaLogin;
                        accountQaProof!.Dispose(); accountQaProof = replacement; accountQaLogin = next; accountQaRecovery = null;
                        feedback = "Вход восстановлен новым ключом. Прежний сеанс отозван; это тот же тестовый профиль."; ShowAccountQa();
                    }
                    catch { replacement.Dispose(); throw; }
                }));
            }
            if (accountQaRevokedLogin != null)
                ActionButton("AccountQaVerifyRevoked", "Проверить отказ прежнему сеансу", () => Run(async () =>
                {
                    RequireAccountQa(); bool refused = false;
                    try { await api!.GetProfileAsync(accountQaRevokedLogin!, lifetime.Token); }
                    catch (R1ApiException error) when (error.Code == "session_revoked" || error.Code == "credential_invalid") { refused = true; }
                    if (!refused) throw new InvalidDataException("Old authority unexpectedly remained usable.");
                    feedback = "Прежний сеанс действительно отклонён сервером."; ShowAccountQa();
                }));
            ActionButton("AccountQaRevoke", "Завершить тестовый сетевой сеанс", () => Run(async () =>
            {
                RequireAccountQa(); await new R1AccountFlow(api!).Revoke(accountQaLogin!, lifetime.Token);
                accountQaLocal!.RevokeCachedSession(); accountQaLogin!.Dispose();
                accountQaLogin = await api!.AuthenticateAsync(accountQaProof!, accountQaKey, "profile_login", lifetime.Token);
                accountQaLocal.SaveSession(accountQaLogin, api.Endpoint); feedback = "Сеанс отозван. Новый вход подтверждён ключом; прогресс не сброшен."; ShowAccountQa();
            }));
            ActionButton("AccountQaDelete", "Удалить только тестовый профиль…", () =>
            {
                RequireAccountQa(); Begin("Подтвердить удаление тестового профиля");
                Paragraph("Это необратимое серверное действие только для созданного здесь тестового профиля. Сохранения А/Б владельца не выбираются.");
                InputField typed = Input("AccountQaDeleteConfirmation", "Для подтверждения напиши DELETE TEST", "");
                ActionButton("AccountQaConfirmDelete", "Подтвердить удаление", () => Run(async () =>
                {
                    RequireAccountQa(); if (typed.text.Trim() != "DELETE TEST") { feedback = "Подтверждение не совпало. Ничего не удалено."; return; }
                    await new R1AccountFlow(api!).DeleteProfile(accountQaProof!, accountQaKey, accountQaLocal!.ProfileKey!, lifetime.Token);
                    accountQaLocal.RevokeCachedSession(); accountQaLogin?.Dispose(); accountQaLogin = null; accountQaDeleted = true;
                    feedback = "Удалён только изолированный тестовый профиль."; ShowAccountQa();
                }));
                ActionButton("AccountQaCancelDelete", "Отмена", ShowAccountQa);
            });
            ActionButton("AccountQaBack", "К своему профилю", ShowAccount);
        }
        private void DisposeAccountQa()
        { accountQaLogin?.Dispose(); accountQaRevokedLogin?.Dispose(); accountQaProof?.Dispose(); accountQaRecovery = null; }
    }
}

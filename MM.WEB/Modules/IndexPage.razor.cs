using Microsoft.AspNetCore.Components;
using MM.Common.Models.Dashboard;
using MudBlazor;

namespace MM.WEB.Modules
{
    public partial class IndexPage
    {
        [Parameter][SupplyParameterFromQuery(Name = "language")] public string? Language { get; set; }
        [Parameter][SupplyParameterFromQuery(Name = "printscreen")] public bool Printscreen { get; set; } = false;

        private MudDialog? DialogCountries { get; set; }
        private MudDialog? DialogCities { get; set; }

        public SumUsers? SumUsers { get; set; }

        private RenderControlState<LastUsersCache?> LastUsersState { get; } = new(initialValue: null, obj => obj?.Data == null || obj.Data.Items.Empty());

        protected override async Task LoadStaticDataAsync()
        {
            var cache = await DashboardApi.GetSumUsers(states: [], Cts.Token);
            SumUsers = cache?.Data;

            var cache2 = await LastUsersApi.GetLastUsers(LastUsersState, Cts.Token);

            foreach (var item in cache2?.Data?.Items ?? [])
            {
                item.CountryObj = item.Country?.GetFieldSettings();
            }
        }

        private double GetPhaseValue(int phase)
        {
            var totUsers = SumUsers?.TotalUsers ?? 0;

            if (phase == 1)
            {
                //do nothing
            }
            else if (phase == 2)
            {
                if (totUsers > 10_000) totUsers -= 10_000;
                else return 0;
            }
            else if (phase == 3)
            {
                if (totUsers > 20_000) totUsers -= 20_000;
                else return 0;
            }
            else if (phase == 4)
            {
                if (totUsers > 30_000) totUsers -= 30_000;
                else return 0;
            }

            if (totUsers < 10_000) return (double)totUsers / 10_000;

            return 1;
        }

        private Color GetPhaseColor(int phase)
        {
            return GetPhaseValue(phase) switch
            {
                1 => Color.Success,
                0 => Color.Default,
                _ => Color.Primary,
            };
        }

        private async Task Login()
        {
            try
            {
                await JsRuntime.Clerk().SignInAsync(Cts.Token);
            }
            catch (Exception ex)
            {
                await ProcessException(ex);
            }
        }

        private async Task DialogCountriesCloseClick()
        {
            await DialogCountries!.CloseAsync();
        }

        private async Task DialogCitiesCloseClick()
        {
            await DialogCities!.CloseAsync();
        }
    }
}
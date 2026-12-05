using Microsoft.Extensions.DependencyInjection;

namespace ekmekci
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            var window = new Window(new AppShell());
#if TEST_KLON
            window.Title = "Ekmekçi TEST";
#else
            window.Title = "Ekmekçi";
#endif
            return window;
        }
    }
}
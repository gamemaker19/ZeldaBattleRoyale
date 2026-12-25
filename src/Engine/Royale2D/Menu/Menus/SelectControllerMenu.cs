using SFML.Window;

namespace Royale2D
{
    public class SelectControllerMenu : Menu
    {
        private List<Joystick.Identification> controllers;
        private List<string> controllerNames;

        public SelectControllerMenu(Menu prevMenu, List<Joystick.Identification> controllers, bool inGame) : base(prevMenu, inGame)
        {
            title = "SELECT CONTROLLER";
            SetDefaultFooter($"{Control.MenuBack}: Back");
            SetTopLine("");

            this.controllers = controllers;
            controllerNames = GetControllerNames(controllers);
            RebuildMenuOptions();
        }

        public override void Update()
        {
            List<Joystick.Identification> connectedControllers = GetConnectedControllers();
            List<string> connectedControllerNames = GetControllerNames(connectedControllers);

            if (!controllerNames.SequenceEqual(connectedControllerNames))
            {
                controllers = connectedControllers;
                controllerNames = connectedControllerNames;
                RebuildMenuOptions();
                cursorY = Math.Min(cursorY, Math.Max(0, menuOptions.Count - 1));
            }

            base.Update();
        }

        public static List<Joystick.Identification> GetConnectedControllers()
        {
            var controllers = new List<Joystick.Identification>();
            var controllerNames = new HashSet<string>();

            for (uint controllerId = 0; controllerId < Joystick.Count; controllerId++)
            {
                if (!Joystick.IsConnected(controllerId)) continue;

                Joystick.Identification identification = Joystick.GetIdentification(controllerId);
                if (!controllerNames.Add(identification.Name)) continue;

                controllers.Add(identification);
            }

            return controllers;
        }

        private void RebuildMenuOptions()
        {
            menuOptions.Clear();
            topLine = controllers.Count > 0
                ? "Select controller to bind"
                : "No controllers detected";

            int maxNameLength = BitmapFont.isSmallTextSharp ? 40 : 20;
            foreach (Joystick.Identification controller in controllers)
            {
                string controllerName = controller.Name;
                if (controllerName.Length > maxNameLength)
                {
                    controllerName = controllerName.Substring(0, maxNameLength - 3) + "...";
                }

                menuOptions.Add(new TransitionMenuOption(controllerName, () => new ControlsMenu(prevMenu!, controller, inGame)));
            }

            if (BitmapFont.isSmallTextSharp) SetSmallMenuOptionsText();
        }

        private static List<string> GetControllerNames(List<Joystick.Identification> controllers)
        {
            var controllerNames = new List<string>();
            foreach (Joystick.Identification controller in controllers)
            {
                controllerNames.Add(controller.Name);
            }

            return controllerNames;
        }
    }
}

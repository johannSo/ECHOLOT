ECHOLOT in Godot, the whole solo game

Play:      ./echolot.x86_64
Measure:   ./measure.sh      (about ten minutes, charger plugged in, other programs closed)

Needs Vulkan. Test: vulkaninfo --summary      Arch with Intel graphics: sudo pacman -S vulkan-intel vulkan-tools
If the picture stays black or the window behaves strangely:   ./echolot.x86_64 --display-driver x11   (or wayland)
Saved games and settings: ~/.local/share/echolot

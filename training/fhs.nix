# For NixOS: an FHS environment to run the uv venvs of conversion and training. It provides the shared libraries
# the PyPI wheels expect, and the gcc that triton uses. Build it with nix-build fhs.nix -o fhs.
# On other Linux distributions, the scripts run without it.
let
  pkgs = (builtins.getFlake "nixpkgs").legacyPackages.x86_64-linux;
in
pkgs.buildFHSEnv {
  name = "graded-english-fhs";
  targetPkgs = p: with p; [
    python312 uv gcc stdenv.cc.cc.lib zlib glib libGL xorg.libX11 openssl
  ];
  runScript = "bash";
}

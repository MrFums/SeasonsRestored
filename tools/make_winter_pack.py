#!/usr/bin/env python3
"""The winter pack's old command: the same as make_season_pack.py --season winter. See that file for the options."""

import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from make_season_pack import main  # noqa: E402

if __name__ == "__main__":
    main()

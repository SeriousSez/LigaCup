"""Local Angular regression with intercepted payment responses. No calls to MobilePay."""
import importlib.util
from functools import partial
from pathlib import Path

spec = importlib.util.spec_from_file_location("returns", Path(__file__).with_name("review-liga6b1.py"))
returns = importlib.util.module_from_spec(spec)
spec.loader.exec_module(returns)
base = returns.base
base.OUT = base.ROOT / "artifacts/liga6b2"
base.OUT.mkdir(exist_ok=True, parents=True)
base.WEB = "http://127.0.0.1:42621"
base.API = "http://127.0.0.1:52621"

if __name__ == "__main__":
    base.main(partial(returns.review, mobilepay=True), with_media=False)


module main (
	clk,
	D,
	Q);
input bit clk;
bit DFF_STATE;
input bit D;
output bit Q;

always_ff @(posedge clk) DFF_STATE <= D;
assign Q = DFF_STATE;



endmodule
